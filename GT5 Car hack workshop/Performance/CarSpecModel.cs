using GT5_Car_hack_workshop.Performance;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// The model a <see cref="CarSpecPanel"/> displays: what could be computed for the
    /// car, plus the game's own stored figures and the tyre grades, so the sheet can
    /// show the game's authority beside the computed numbers.
    /// </summary>
    public sealed record CarSpecModel
    {
        public CarSpec? Spec { get; init; }

        /// <summary>The game's own last-computed figures from the save's garage table,
        /// when readable. Never a recomputation by this editor.</summary>
        public StoredGarageFigures? Stored { get; init; }

        public string CarLabel { get; init; } = "";

        public string TyreFront { get; init; } = "";

        public string TyreRear { get; init; } = "";

        public static CarSpecModel Empty { get; } = new();
    }
}