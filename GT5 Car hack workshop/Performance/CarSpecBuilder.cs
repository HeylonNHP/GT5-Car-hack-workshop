using System;
using System.Collections.Generic;
using GT5_Car_hack_workshop.Services;
using GT5_Car_hack_workshop.Models;
using GT5_Car_hack_workshop.Performance;
using ByteUtils = GT5_Car_hack_workshop.ByteUtils;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// Turns (save, Moff) into the spec the car-spec panel shows: a
    /// <see cref="Performance.CarSpecInput"/> built from the fitted part keys through
    /// the ONE descriptor list (<see cref="Models.PartCatalogue.Categories"/>,
    /// ignoring 0xFFFF = 'not a part'), run through
    /// <see cref="Performance.CarSpecCalculator"/> with the game data store, plus the
    /// game's own stored figures read back from the save and the tyre grades.
    /// </summary>
    public static class CarSpecBuilder
    {
        /// <summary>Builds the calculator's input from the fitted keys in the record.</summary>
        public static Performance.CarSpecInput BuildInput(byte[]? save, int moff)
        {
            if (save is null || moff <= 0)
                return new Performance.CarSpecInput();

            var fitted = new List<(int Category, ushort Key)>();
            foreach (var category in PartCatalogue.Categories)
            {
                // Tyres are grade codes, not physics-bearing part keys; engine and
                // chassis are carried by their own fields below.
                if (category.FieldKind == PartFieldKind.TyreSlotKey) continue;
                if (category.TableId is 13 or 7) continue;

                try
                {
                    var value = PartFieldCodec.Read(save, moff, category);
                    if (value != PerformanceConstants.NoPartKey)
                        fitted.Add((category.TableId, value));
                }
                catch (Exception)
                {
                    // A field that does not fit the save is not a fitted part.
                }
            }

            // The window weight-reduction slot sits between weight and displacement,
            // outside the descriptor list (the editor does not ship that table): reading
            // it here only tells the sheet WHEN the curb mass carries an unknown factor.
            var window = ByteUtils.BytesToUshort(save[moff - 185], save[moff - 184]);
            if (window != PerformanceConstants.NoPartKey)
                fitted.Add((34, window));

            return new Performance.CarSpecInput
            {
                ChassisKey = ByteUtils.BytesToUshort(save[moff - 217], save[moff - 216]),
                EngineKey = ByteUtils.BytesToUshort(save[moff - 213], save[moff - 212]),
                FittedParts = fitted
            };
        }

        /// <summary>Builds everything the panel displays for the current car.</summary>
        public static CarSpecModel BuildModel(byte[]? save, int moff, string carLabel = "")
        {
            if (save is null || moff <= 0)
                return CarSpecModel.Empty;

            var model = new CarSpecModel { CarLabel = carLabel };

            try
            {
                model = model with { Spec = Performance.CarSpecCalculator.Compute(BuildInput(save, moff), GameDataStore.Shared) };
            }
            catch (Exception)
            {
                // No spec at all degrades to the empty sheet.
            }

            // The 'Horsepower multiplier': the save's own byte at the record offset +1,
            // the field the main window's "Horsepower multiplier" box writes. The game
            // appears to read it as a torque/power multiplier, but the exact factor is an
            // unconfirmed hypothesis: a value/4 factor only fits this car's torque ratio
            // by a coincidence of magnitude (the torque ratio is 63.13x), while the ratio
            // seen on power is larger (70.9x) because the game's peak rpm also moves.
            // 0 is stock. Read straight from the save (bounds-checked) so the sheet can
            // explain why the game's stored figures and this panel's computed curve
            // disagree.
            try
            {
                if (moff + 1 >= 0 && moff + 1 < save.Length)
                    model = model with { HackMultiplierByte = save[moff + 1] };
            }
            catch (Exception)
            {
                // The multiplier stays 0 when unreadable.
            }

            try
            {
                var chs = ByteUtils.BytesToUshort(save[moff - 217], save[moff - 216]);
                var eng = ByteUtils.BytesToUshort(save[moff - 213], save[moff - 212]);
                model = model with { Stored = SaveGarageReader.Read(save, chs, eng) };
            }
            catch (Exception)
            {
                // Stored figures stay null on failure.
            }

            try
            {
                var front = PartFieldCodec.Read(save, moff, PartCatalogue.Get(51));
                var rear = PartFieldCodec.Read(save, moff, PartCatalogue.Get(52));
                model = model with
                {
                    TyreFront = GradeLabel(front),
                    TyreRear = GradeLabel(rear)
                };
            }
            catch (Exception)
            {
                // Tyres stay blank on failure.
            }

            return model;
        }

        /// <summary>The tyre grade's plain name, or raw hex when the slot is unnamed.</summary>
        private static string GradeLabel(ushort slot)
            => slot < PartCatalogueStore.TyreGrades.Count
                ? PartCatalogueStore.TyreGrades[slot]
                : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:X2}", slot & 0xFF);
    }
}