using System.Collections.Generic;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>One point of a car's torque/power curve after fitted parts were applied.</summary>
    /// <param name="Rpm">Engine speed (rpm).</param>
    /// <param name="TorqueKgm">Torque at this point (kgf·m).</param>
    /// <param name="PowerPs">Power at this point (PS), from torque x rpm / 716.2.</param>
    public sealed record TorqueCurvePoint(double Rpm, double TorqueKgm, double PowerPs);

    /// <summary>
    /// The curve a car produces: rpm points in ascending order, each with torque and
    /// power. Peak values are derived here once so the graph and the sheet agree.
    /// </summary>
    public sealed record TorqueCurve
    {
        /// <summary>The curve's points, ascending by rpm.</summary>
        public required IReadOnlyList<TorqueCurvePoint> Points { get; init; }

        /// <summary>Highest torque on the curve (kgf·m).</summary>
        public double PeakTorqueKgm { get; private init; }

        /// <summary>Rpm of <see cref="PeakTorqueKgm"/>.</summary>
        public double PeakTorqueRpm { get; private init; }

        /// <summary>Highest power on the curve (PS) - the game's Max Power.</summary>
        public double MaxPowerPs { get; private init; }

        /// <summary>Rpm of <see cref="MaxPowerPs"/>.</summary>
        public double MaxPowerRpm { get; private init; }

        public static TorqueCurve Create(IReadOnlyList<TorqueCurvePoint> points)
        {
            double peakTq = 0, peakTqRpm = 0, peakPs = 0, peakPsRpm = 0;
            foreach (var p in points)
            {
                if (p.TorqueKgm > peakTq)
                {
                    peakTq = p.TorqueKgm;
                    peakTqRpm = p.Rpm;
                }
                if (p.PowerPs > peakPs)
                {
                    peakPs = p.PowerPs;
                    peakPsRpm = p.Rpm;
                }
            }

            return new TorqueCurve
            {
                Points = points,
                PeakTorqueKgm = peakTq,
                PeakTorqueRpm = peakTqRpm,
                MaxPowerPs = peakPs,
                MaxPowerRpm = peakPsRpm
            };
        }
    }
}