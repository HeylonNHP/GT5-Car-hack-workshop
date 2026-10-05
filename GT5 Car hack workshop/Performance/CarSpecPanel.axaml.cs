using System;
using System.Globalization;
using Avalonia.Controls;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// Reusable car-spec sheet. It computes nothing itself: the caller pushes a
    /// <see cref="CarSpecModel"/> (built by <c>Services.CarSpecBuilder</c>) and this
    /// control lays it out styled like the game's Set-Up sheet - a dark card, the
    /// game's yellow-value + grey-unit figure styling - with the game's own stored
    /// figures beside the computed ones when available.
    /// <para>
    /// The computed curve is a parts-only preview: it folds in the fitted parts' torque
    /// modifiers but not the save's "Horsepower multiplier" byte (the record's offset
    /// +1), which the game applies as a further torque/power multiplier. When that byte
    /// is set, the game's own stored figures lead the sheet and the computed curve is
    /// labelled as the pre-multiplier preview it is. Performance Points are never
    /// computed here (they are not computable outside the game); only the game's own
    /// stored PP is ever shown, always labelled as the game's figure.
    /// </para>
    /// </summary>
    public partial class CarSpecPanel : UserControl
    {
        public CarSpecPanel()
        {
            InitializeComponent();
        }

        /// <summary>Pushes a model in. Null degrades to the empty sheet.</summary>
        public void Update(CarSpecModel? model)
        {
            var spec = model?.Spec;
            var curve = spec?.Curve;
            var stored = model?.Stored;
            var hack = model?.HackMultiplierByte ?? 0;

            CarLabel.Text = model?.CarLabel ?? string.Empty;

            // The game's own stored figures lead only when the car has them AND the hack
            // multiplier is set - that is when the two genuinely disagree. Otherwise the
            // computed figure is the headline (and keeps the estimate marker).
            var gameLeads = stored is not null && hack != 0;

            EstimateTag.IsVisible = !gameLeads && spec?.CurveIsEstimate == true;

            // The graph always draws the computed curve; say plainly that it is the
            // parts-only preview, never the game's own plotted figure.
            if (curve is not null)
            {
                CurveGraph.IsVisible = true;
                CurveGraph.Curve = curve;
                GraphCaptionText.IsVisible = true;
                GraphCaptionText.Text =
                    "Curve: computed parts-only preview (before the multiplier) - not the game's figure.";
            }
            else
            {
                CurveGraph.IsVisible = false;
                GraphCaptionText.IsVisible = false;
            }

            // Max. Power.
            double computedBhp = curve is not null ? Math.Round(spec!.MaxPowerBhp) : 0;
            double computedPs = curve is not null ? Math.Round(curve.MaxPowerPs) : 0;
            double gameBhp = stored is not null ? Math.Round(stored.Power * PerformanceConstants.BhpPerPs) : 0;

            if (gameLeads)
            {
                PowerValueText.Text = gameBhp.ToString(CultureInfo.InvariantCulture);
                PowerDetailText.Text = $"game's stored figure · {stored!.Power} PS";
                if (curve is not null)
                {
                    PowerPreviewText.IsVisible = true;
                    PowerPreviewText.Text =
                        $"parts-only preview (before the multiplier): {computedBhp} BHP · {computedPs} PS"
                        + (spec!.CurveIsEstimate ? " (estimate)" : string.Empty);
                }
                else
                {
                    PowerPreviewText.IsVisible = false;
                }
            }
            else if (curve is not null)
            {
                PowerValueText.Text = computedBhp.ToString(CultureInfo.InvariantCulture);
                var detail = $"{computedPs} PS computed";
                if (stored is not null)
                    detail += $" · game: {stored.Power} PS ({gameBhp} BHP)";
                PowerDetailText.Text = detail;
                PowerPreviewText.IsVisible = false;
            }
            else if (stored is not null)
            {
                PowerValueText.Text = gameBhp.ToString(CultureInfo.InvariantCulture);
                PowerDetailText.Text = $"game's stored figure · {stored.Power} PS";
                PowerPreviewText.IsVisible = false;
            }
            else
            {
                PowerValueText.Text = "—";
                PowerDetailText.Text = "no engine curve in this game data";
                PowerPreviewText.IsVisible = false;
            }

            // The hack multiplier, stated on the panel because it is the reason the
            // computed curve and the game's figures differ. Never hidden in a tooltip.
            if (hack != 0)
            {
                MultiplierText.IsVisible = true;
                var factor = hack / 4.0;
                MultiplierText.Text =
                    $"Hack multiplier is set (value {hack}): it likely scales the game's torque and power, "
                    + $"but the factor is an unconfirmed hypothesis - {hack}/4 = {factor.ToString("0.##", CultureInfo.InvariantCulture)}x "
                    + "only happens to fit this car's torque ratio by a coincidence of magnitude, and the ratio seen on "
                    + "power is larger because the game's peak rpm also moves. This panel's computed curve does not include "
                    + "the multiplier, so the game's real figures are far higher.";
            }
            else
            {
                MultiplierText.IsVisible = false;
            }

            // Weight: computed curb mass, the game's stored mass beside it.
            if (spec is not null)
            {
                WeightValueText.Text = Math.Round(spec.MassKg).ToString(CultureInfo.InvariantCulture);
                var detail = string.Empty;
                if (stored is not null) detail += $"game: {stored.Mass} kg";
                if (spec.MassIsEstimate) detail += (detail.Length > 0 ? " · " : string.Empty) + "mass approximated";
                WeightDetailText.Text = detail;
            }
            else
            {
                WeightValueText.Text = "—";
                WeightDetailText.Text = stored is not null ? $"game: {stored.Mass} kg" : string.Empty;
            }

            // Peak torque: always computed here, never the game's stored figure (the save
            // has no torque column - the game recomputes it and never stores it).
            if (curve is not null)
            {
                TorqueValueText.Text = curve.PeakTorqueKgm.ToString("0.0", CultureInfo.InvariantCulture);
                TorqueUnitText.Text = $"kgfm @ {(int)curve.PeakTorqueRpm} rpm";
                TorqueDetailText.Text = hack != 0
                    ? "parts-only (computed, not the game's) - the game's real torque will be much higher with the multiplier set"
                    : "parts-only (computed, never the game's stored figure)";
            }
            else
            {
                TorqueValueText.Text = "—";
                TorqueUnitText.Text = "kgfm";
                TorqueDetailText.Text = string.Empty;
            }

            // Tyres.
            TyreFrontText.Text = model?.TyreFront ?? string.Empty;
            TyreRearText.Text = model?.TyreRear ?? string.Empty;

            // The note: the estimate explanation, plus the game's stored PP when known
            // (PP itself is never computed here).
            var note = spec?.EstimateNote ?? string.Empty;
            if (stored is not null)
                note = (note.Length > 0 ? note + " " : string.Empty)
                       + $"Game stored: PP {stored.Pp}, power at {stored.PowerRpm} rpm.";
            NoteText.Text = note.Length > 0 ? note : "Load a GT5.0 save and read one in.";
        }
    }
}
