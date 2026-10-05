using System;
using System.Collections.Generic;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>The engine row's stock curve, as read from the game's SpecDB.</summary>
    /// <param name="Rpm">One rpm per point (rpm), ascending.</param>
    /// <param name="TorqueKgm">One torque per point (kgf·m), parallel to <see cref="Rpm"/>.</param>
    /// <param name="PsValue">The row's own stored power figure (PS).</param>
    /// <param name="TorqueValue">The row's own stored torque figure (kgf·m x 100).</param>
    public sealed record EngineCurveData(
        IReadOnlyList<double> Rpm,
        IReadOnlyList<double> TorqueKgm,
        int PsValue,
        int TorqueValue);

    /// <summary>
    /// Everything the calculator needs, expressed as game-table lookups so the module
    /// needs no save access and no Avalonia. The runtime implementation is
    /// <c>Services.GameDataStore</c>, which reads the generated partscatalogue.db.
    /// </summary>
    public interface ICarSpecGameData
    {
        /// <summary>The stock torque curve for an engine/chassis part key, or null.</summary>
        EngineCurveData? EngineCurve(int category, ushort partKey);

        /// <summary>The part's mass contribution in kg, or null (e.g. the chassis's curb mass).</summary>
        int? MassKg(int category, ushort partKey);

        /// <summary>The part's weight effect in per-mille (940 = x0.94), or null.</summary>
        int? WeightEffectPerMille(int category, ushort partKey);

        /// <summary>The part's three torque modifiers as percentages (100 = x1.00), or null.</summary>
        (int Mod1, int Mod2, int Mod3)? TorqueMods(int category, ushort partKey);
    }

    /// <summary>
    /// A car as the calculator sees it: which chassis and engine are fitted, plus every
    /// other fitted part key (already narrowed to the families that may carry a
    /// computable effect). Pure data - no save access happens here.
    /// </summary>
    public sealed record CarSpecInput
    {
        public ushort ChassisKey { get; init; } = PerformanceConstants.NoPartKey;

        public ushort EngineKey { get; init; } = PerformanceConstants.NoPartKey;

        /// <summary>Every OTHER fitted key: (game table id, part key). Tyre keys are
        /// not parts and must not be listed here.</summary>
        public IReadOnlyList<(int Category, ushort Key)> FittedParts { get; init; } =
            Array.Empty<(int, ushort)>();
    }
}