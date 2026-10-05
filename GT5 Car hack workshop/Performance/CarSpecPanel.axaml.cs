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
    /// BHP/PP/mass figures beside the computed ones when available.
    /// <para>
    /// Performance Points are never computed here (they are not computable outside the
    /// game); only the game's own stored PP is ever shown, always labelled as the
    /// game's figure.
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

            CarLabel.Text = model?.CarLabel ?? string.Empty;
            EstimateTag.IsVisible = spec?.CurveIsEstimate == true;

            // Max. Power: the computed figure leads (BHP, the unit the game shows),
            // the detail line carries the computed PS and the game's own stored pair.
            if (curve is not null)
            {
                CurveGraph.IsVisible = true;
                CurveGraph.Curve = curve;
                PowerValueText.Text = Math.Round(spec!.MaxPowerBhp).ToString(CultureInfo.InvariantCulture);
                var detail = $"{Math.Round(curve.MaxPowerPs)} PS computed";
                if (stored is not null)
                    detail += $" · game: {stored.Power} PS ({Math.Round(stored.Power * 0.98632)} BHP)";
                PowerDetailText.Text = detail;
            }
            else
            {
                CurveGraph.IsVisible = false;
                PowerValueText.Text = "—";
                PowerDetailText.Text = stored is not null
                    ? $"game: {stored.Power} PS ({Math.Round(stored.Power * 0.98632)} BHP)"
                    : "no engine curve in this game data";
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

            // Peak torque
            if (curve is not null)
            {
                TorqueValueText.Text = curve.PeakTorqueKgm.ToString("0.0", CultureInfo.InvariantCulture);
                TorqueUnitText.Text = $"kgfm @ {(int)curve.PeakTorqueRpm} rpm";
            }
            else
            {
                TorqueValueText.Text = "—";
                TorqueUnitText.Text = "kgfm";
            }

            // Tyres
            TyreFrontText.Text = model?.TyreFront ?? string.Empty;
            TyreRearText.Text = model?.TyreRear ?? string.Empty;

            // The note: the estimate explanation, or the game's stored PP when known
            // (PP itself is never computed here).
            var note = spec?.EstimateNote ?? string.Empty;
            if (stored is not null)
                note = (note.Length > 0 ? note + " " : string.Empty)
                       + $"Game stored: PP {stored.Pp}, power at {stored.PowerRpm} rpm.";
            NoteText.Text = note.Length > 0 ? note : "Load a GT5.0 save and read one in.";
        }
    }
}