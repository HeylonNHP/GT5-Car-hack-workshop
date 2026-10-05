using System.Collections.Generic;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// The game's own conversion constants, pinned this session against the game's
    /// stored figures (ENGINE.dbt rows reproduce their PsValue with these).
    /// </summary>
    public static class PerformanceConstants
    {
        /// <summary>
        /// PS from torque and rpm: PS = torque(kgm) x rpm / 716.2.
        /// The ENGINE row's PsValue is reproduced from the curve's peak with this
        /// (checked on the Atenza Sport 25Z: 171.2 vs its stored 170, 0.7 per cent;
        /// CR-X SiR: 160.1 vs 160). 716.2 is the kW-per-(kgm·rpm) conversion for PS.
        /// </summary>
        public const double PspPerKgmRpm = 716.2;

        /// <summary>
        /// BHP from PS: the game's own Set-Up sheet shows Max Power in BHP while the
        /// save's t_garage.power stores PS. The Atenza save stores power=824 (PS) and
        /// its screen shows 813 BHP: 824 x 0.98632 = 813.1, so the game's factor is
        /// exactly the mechanical-horsepower conversion.
        /// </summary>
        public const double BhpPerPs = 0.98632;

        /// <summary>How many points an ENGINE torque curve row carries.</summary>
        public const int CurvePointCount = 24;

        /// <summary>
        /// Weight effects (the LIGHTWEIGHT stage rows and the window-reduction rows)
        /// are per-mille: 940 = x0.94. Fitted parts' torque modifiers are percentages
        /// with 100 = x1.00, on the same per-mille-like scale.
        /// </summary>
        public const int PerMilleUnit = 1000;

        /// <summary>
        /// A part field holding 0xFFFF is 'not a part' (stock/none) and never carries
        /// a computable effect.
        /// </summary>
        public const ushort NoPartKey = 0xFFFF;
    }

    /// <summary>
    /// Which game tables carry torque modifiers, and where their three columns sit in
    /// the row record. Pinned this session: NATUNE and TURBINEKIT keep the triple after
    /// the i32 Price at +0 (tqm1/2/3 at +4/+6/+8); COMPUTER, MUFFLER, CATALYST,
    /// AIR_CLEANER and the two manifolds start their row with the triple (+0/+2/+4);
    /// SUPERCHARGER likewise at +0/+2/+4. DISPLACEMENT (16) and INTERCOOLER (18) have
    /// no .dbt file in the SpecDB extract at all, so their parts can never apply an
    /// effect here - a car fitted with either is always marked an estimate.
    /// </summary>
    public static class TorqueModTables
    {
        /// <summary>Table id -> row offset of TorqueMod1 (Mod2/Mod3 follow at +2/+4).</summary>
        public static readonly IReadOnlyDictionary<int, int> CategoryOffset =
            new Dictionary<int, int>
            {
                { 14, 4 },  // NATUNE       (Price i32 at +0, tqm at +4/+6/+8)
                { 15, 4 },  // TURBINEKIT   (Price i32 at +0, tqm at +4/+6/+8)
                { 17, 0 },  // COMPUTER     (tqm at +0/+2/+4)
                { 19, 0 },  // MUFFLER      (tqm at +0/+2/+4)
                { 30, 0 },  // CATALYST     (tqm at +0/+2/+4)
                { 31, 0 },  // AIR_CLEANER  (tqm at +0/+2/+4)
                { 28, 0 },  // INTAKE_MANIFOLD   (tqm at +0/+2/+4)
                { 29, 0 },  // EXHAUST_MANIFOLD  (tqm at +0/+2/+4)
                { 27, 0 },  // SUPERCHARGER (tqm at +0/+2/+4, band values)
            };
    }
}