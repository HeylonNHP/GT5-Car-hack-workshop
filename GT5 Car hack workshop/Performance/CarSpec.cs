namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// What could be computed for one car. Everything here is either derived from the
    /// game's own data (mass, curve) or is a clearly-labelled estimate; nothing about
    /// Performance Points is computed here - PP is not computable outside the game, so
    /// the display only shows the game's own stored PP when available.
    /// </summary>
    public sealed record CarSpec
    {
        public double MassKg { get; init; }

        public double PeakTorqueKgm { get; init; }

        public double PeakTorqueRpm { get; init; }

        /// <summary>The curve's peak in PS - the game's 'Max. Power' before its BHP conversion.</summary>
        public double MaxPowerPs { get; init; }

        /// <summary><see cref="MaxPowerPs"/> as BHP (x 0.98632), the figure the game shows.</summary>
        public double MaxPowerBhp { get; init; }

        /// <summary>The curve as points, or null when the car has no engine row to read.</summary>
        public TorqueCurve? Curve { get; init; }

        /// <summary>
        /// True when the curve is an estimate: any fitted part carried torque modifiers
        /// (their band blend across the curve is an approximation of the game's own
        /// boost model). Never silently label an estimate as exact.
        /// </summary>
        public bool CurveIsEstimate { get; init; }

        /// <summary>True when the mass could not be fully derived (unknown window
        /// reduction, or a stage row that could not be read).</summary>
        public bool MassIsEstimate { get; init; }

        /// <summary>Why the spec is (or is not) an estimate, shown on the sheet.</summary>
        public string EstimateNote { get; init; } = "";
    }
}