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

        /// <summary>
        /// The byte at the record's <c>Moff+1</c> - the field the main window's own
        /// "Horsepower multiplier" box writes. The game appears to read it as a
        /// torque/power multiplier, but the exact factor is an unconfirmed hypothesis:
        /// a <c>value/4</c> factor only fits this car's torque ratio by a coincidence of
        /// magnitude (the torque ratio is 63.13x), while the ratio seen on power is
        /// larger (70.9x) because the game's peak rpm also moves. 0 is the stock
        /// behaviour (no multiplier). Read straight from the save, never recomputed - it
        /// is the reason the game's stored figures and this panel's computed curve
        /// disagree on a hacked car.
        /// </summary>
        public int HackMultiplierByte { get; init; }

        public string CarLabel { get; init; } = "";

        public string TyreFront { get; init; } = "";

        public string TyreRear { get; init; } = "";

        public static CarSpecModel Empty { get; } = new();
    }
}