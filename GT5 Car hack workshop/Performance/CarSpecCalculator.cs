using System;
using System.Collections.Generic;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// Computes a car's mass and torque/power curve from its fitted part keys and the
    /// game's SpecDB data. UI-free and save-free: everything comes in as
    /// <see cref="CarSpecInput"/> + <see cref="ICarSpecGameData"/>, so the same maths
    /// runs wherever a car is placed (main window, tuning shop dialog, ...).
    /// </summary>
    public static class CarSpecCalculator
    {
        /// <summary>
        /// Computes the full spec. When the fitted engine key resolves to a torque
        /// curve, the curve and Max Power come out with it; when it does not, this
        /// falls back to the mass-only model (curve null).
        /// </summary>
        public static CarSpec? Compute(CarSpecInput input, ICarSpecGameData gameData)
        {
            var stock = StockCurveOf(input, gameData);
            var notes = new List<string>();

            var mass = MassOf(input, gameData, notes, out var massIsEstimate);
            if (stock is null)
            {
                if (mass is null && !massIsEstimate) return null;

                // No engine row to read: the mass is all that can be said, so say that
                // plainly instead of inventing a curve.
                return new CarSpec
                {
                    MassKg = mass ?? 0,
                    MassIsEstimate = massIsEstimate,
                    EstimateNote = NoteLine(curveIsEstimate: false, massIsEstimate, notes)
                };
            }

            var basePoints = stock.Points;
            var multipliers = new double[basePoints.Count];
            Array.Fill(multipliers, 1.0);

            var curveIsEstimate = false;
            var modifying = 0;
            foreach (var (category, key) in input.FittedParts)
            {
                if (key == PerformanceConstants.NoPartKey) continue;

                // Only the families whose tables DO carry torque modifiers can touch
                // the curve; everything else (brakes, clutch, ...) has no decodable
                // torque effect and changes nothing here.
                if (!TorqueModTables.CategoryOffset.ContainsKey(category))
                {
                    curveIsEstimate = true; // family may carry an undecodable effect
                    notes.Add($"{FamilyName(category)}: effect not decodable from game data");
                    continue;
                }

                var mods = gameData.TorqueMods(category, key);
                if (mods is null)
                {
                    curveIsEstimate = true;
                    notes.Add($"{FamilyName(category)}: part row not in game data");
                    continue;
                }

                var (m1, m2, m3) = mods.Value;
                var shape = m1 == m2 && m2 == m3 ? "flat" : "band";
                curveIsEstimate = true;
                modifying++;
                for (var i = 0; i < basePoints.Count; i++)
                    multipliers[i] *= shape == "flat"
                        ? m1 / 100.0
                        : BandFactor(basePoints[i].Rpm, stock.RpmFirst, stock.RpmLast, m1, m2, m3);
                notes.Add($"{FamilyName(category)}: x{(m1 / 100.0):0.00}" +
                          (shape == "band" ? $"/x{(m2 / 100.0):0.00}/x{(m3 / 100.0):0.00} band blend" : " flat"));
            }

            var points = new List<TorqueCurvePoint>(basePoints.Count);
            for (var i = 0; i < basePoints.Count; i++)
            {
                var p = basePoints[i];
                var kgm = p.TorqueKgm * multipliers[i];
                points.Add(new TorqueCurvePoint(p.Rpm, kgm, kgm * p.Rpm / PerformanceConstants.PspPerKgmRpm));
            }
            var modified = TorqueCurve.Create(points);

            return new CarSpec
            {
                MassKg = mass ?? 0,
                Curve = modified,
                PeakTorqueKgm = modified.PeakTorqueKgm,
                PeakTorqueRpm = modified.PeakTorqueRpm,
                MaxPowerPs = modified.MaxPowerPs,
                MaxPowerBhp = modified.MaxPowerPs * PerformanceConstants.BhpPerPs,
                CurveIsEstimate = curveIsEstimate,
                MassIsEstimate = massIsEstimate,
                EstimateNote = NoteLine(curveIsEstimate, massIsEstimate, notes)
            };
        }

        /// <summary>
        /// The mass model for cars with no engine row (special/unknown engines): the
        /// chassis's curb mass times the fitted reduction stage's weight effect.
        /// Returns null when there is no chassis row to read either.
        /// </summary>
        public static CarSpec? ComputeMass(CarSpecInput input, ICarSpecGameData gameData)
        {
            var notes = new List<string>();
            var mass = MassOf(input, gameData, notes, out var massIsEstimate);
            if (mass is null && !massIsEstimate) return null;

            return new CarSpec
            {
                MassKg = mass ?? 0,
                MassIsEstimate = massIsEstimate,
                EstimateNote = NoteLine(false, massIsEstimate, notes)
            };
        }

        /// <summary>The car's stock curve straight from the fitted engine's row, or null.
        /// The used prefix rule: the game lays used values first and zeros after; points
        /// where the rpm axis has dropped to 0 are the tail, so both arrays must be live.</summary>
        private static StockCurve? StockCurveOf(CarSpecInput input, ICarSpecGameData gameData)
        {
            if (input.EngineKey == PerformanceConstants.NoPartKey)
                return null;

            var data = gameData.EngineCurve(13, input.EngineKey);
            if (data is null || data.Rpm.Count == 0)
                return null;

            var points = new List<TorqueCurvePoint>(data.Rpm.Count);
            for (var i = 0; i < data.Rpm.Count; i++)
            {
                var rpm = data.Rpm[i];
                var kgm = data.TorqueKgm[i];
                if (rpm <= 0 || kgm <= 0) continue;
                points.Add(new TorqueCurvePoint(rpm, kgm, kgm * rpm / PerformanceConstants.PspPerKgmRpm));
            }
            if (points.Count == 0)
                return null;

            return new StockCurve
            {
                Points = points,
                RpmFirst = points[0].Rpm,
                RpmLast = points[^1].Rpm
            };
        }

        /// <summary>
        /// Curb mass = the chassis row's MassKg (pinned at u16 BE @ +6, settled this
        /// session against the game's saved t_garage.mass: 940 x 0.90 = the Eunos'
        /// saved 846 exactly; the RAM's 2390 with no stage fitted), times the fitted
        /// reduction stage's per-mille factor. The window-weight-reduction key is
        /// fitted on top of a stage in the game but its row lives in a table this
        /// SpecDB extract does not ship, so cars with one fitted get their mass
        /// marked an estimate.
        /// </summary>
        private static double? MassOf(CarSpecInput input, ICarSpecGameData gameData,
            List<string> notes, out bool massIsEstimate)
        {
            massIsEstimate = false;
            if (input.ChassisKey == PerformanceConstants.NoPartKey)
            {
                massIsEstimate = true;
                notes.Add("no chassis key");
                return null;
            }

            var baseKg = gameData.MassKg(7, input.ChassisKey);
            if (baseKg is not { } kg)
            {
                massIsEstimate = true;
                notes.Add("chassis row not in game data");
                return null;
            }

            foreach (var (category, key) in input.FittedParts)
            {
                if (key == PerformanceConstants.NoPartKey) continue;
                var we = gameData.WeightEffectPerMille(category, key);
                if (we is { } perMille)
                {
                    kg = (int)(kg * perMille / (double)PerformanceConstants.PerMilleUnit);
                }
                else
                {
                    // A weight source is fitted but its row is not decodable here.
                    massIsEstimate = true;
                    notes.Add($"{FamilyName(category)}: its own factor unreadable with this game data");
                }
            }

            return kg;
        }

        /// <summary>
        /// The band blend across three percentages, piecewise-linear with tqm1 at the
        /// low rpm end, tqm2 at the middle and tqm3 at the high end. Documented as an
        /// estimate (see <see cref="Compute"/>'s remarks).
        /// </summary>
        private static double BandFactor(double rpm, double rFirst, double rLast, int m1, int m2, int m3)
        {
            var t = rLast > rFirst ? (rpm - rFirst) / (rLast - rFirst) : 0.0;
            if (t <= 0.5)
                return (m1 + (m2 - m1) * 2 * t) / 100.0;
            return (m2 + (m3 - m2) * 2 * (t - 0.5)) / 100.0;
        }

        /// <summary>Short game-family names for the note and flag text.</summary>
        public static string FamilyName(int tableId) => tableId switch
        {
            2 => "brakes", 3 => "brake controller", 4 => "suspension", 7 => "chassis",
            11 => "drivetrain", 12 => "transmission", 14 => "NA tune", 15 => "turbo kit",
            17 => "computer (ECU)", 18 => "intercooler", 19 => "exhaust", 20 => "clutch",
            21 => "flywheel", 22 => "propeller shaft", 23 => "LSD", 26 => "NOS",
            27 => "supercharger", 28 => "intake manifold", 29 => "exhaust manifold",
            30 => "catalyst", 31 => "air cleaner", 34 => "window reduction",
            _ => $"table {tableId}"
        };

        private static string NoteLine(bool curveIsEstimate, bool massIsEstimate, List<string> notes)
        {
            // No per-part diagnostics here: they used to be appended in brackets and ran to a
            // dozen wrapped lines, which buried the figures. The panel's estimate tag carries
            // the caveat, and the detail was only ever useful when debugging the decoders.
            if (curveIsEstimate)
                return massIsEstimate
                    ? "Estimate: fitted parts change the torque curve, and the game's per-part values are not in the game data. Mass is approximate as well."
                    : "Estimate: fitted parts change the torque curve; the game's per-part values are not in the game data.";
            return massIsEstimate
                ? "Estimate: mass approximated - the game's per-part values are not in the game data."
                : "Exact: the engine's own curve; no fitted part changed it.";
        }

        /// <summary>The curve under construction: the stock points plus a parallel
        /// array of folded-per-point modifiers.</summary>
        private sealed class StockCurve
        {
            public required IReadOnlyList<TorqueCurvePoint> Points { get; init; }
            public double RpmFirst { get; init; }
            public double RpmLast { get; init; }
        }
    }
}