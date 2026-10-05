using System;
using System.Collections.Generic;
using System.IO;
using GT5_Car_hack_workshop.Models;
using GT5_Car_hack_workshop.Performance;
using GT5_Car_hack_workshop.Services;
using Microsoft.Data.Sqlite;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>
    /// Lazy, one-shot reader of the performance columns the generator added to the
    /// parts catalogue (<c>Services.generate_performance_data.py</c> output): mass,
    /// weight effects, torque modifiers and engine torque curves. Everything is loaded
    /// once into small dictionaries keyed (Category, PartKey) and the connection is
    /// closed; a missing or old catalogue (no new columns) is never fatal - the spec
    /// module then sees no data and labels its output accordingly.
    /// <para>
    /// Implements <see cref="ICarSpecGameData"/>, so <c>Performance.CarSpecCalculator</c>
    /// runs against this store without knowing where the data came from.
    /// </para>
    /// </summary>
    public sealed class GameDataStore : ICarSpecGameData
    {
        /// <summary>The catalogue file name, resolved the same way <see cref="PartCatalogueStore"/> does.</summary>
        public const string FileName = PartCatalogueStore.FileName;

        /// <summary>The tables whose rows carry the three torque-modifier columns.</summary>
        public static readonly int[] ModifierCategories = { 14, 15, 17, 19, 27, 28, 29, 30, 31 };

        public static GameDataStore Shared { get; } = new();

        private bool _attempted;

        private Dictionary<(int Category, ushort Key), EngineCurveData> _engine = new();
        private Dictionary<(int Category, ushort Key), int> _massKg = new();
        private Dictionary<(int Category, ushort Key), int> _weightEffect = new();
        private Dictionary<(int Category, ushort Key), (int, int, int)> _torqueMods = new();

        /// <summary>True when the catalogue held the engine curves table at all.</summary>
        public bool HasEngineData
        {
            get { EnsureLoaded(); return _engine.Count > 0; }
        }

        public int EngineCurveCount
        {
            get { EnsureLoaded(); return _engine.Count; }
        }

        public EngineCurveData? EngineCurve(int category, ushort partKey)
        {
            EnsureLoaded();
            return _engine.TryGetValue((category, partKey), out var curve) ? curve : null;
        }

        public int? MassKg(int category, ushort partKey)
        {
            EnsureLoaded();
            return _massKg.TryGetValue((category, partKey), out var kg) ? kg : null;
        }

        public int? WeightEffectPerMille(int category, ushort partKey)
        {
            EnsureLoaded();
            return _weightEffect.TryGetValue((category, partKey), out var we) ? we : null;
        }

        public (int Mod1, int Mod2, int Mod3)? TorqueMods(int category, ushort partKey)
        {
            EnsureLoaded();
            return _torqueMods.TryGetValue((category, partKey), out var mods) ? mods : null;
        }

        private void EnsureLoaded()
        {
            if (_attempted) return;
            _attempted = true;

            var path = Path.Combine(AppContext.BaseDirectory, FileName);
            if (!File.Exists(path)) return;

            try
            {
                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = path,
                    Mode = SqliteOpenMode.ReadOnly
                }.ToString());
                conn.Open();

                // Engine curves: BLOBs are the game's own 48/24-byte records, read point
                // by point without allocation-heavy decoding.
                try
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT Category, PartKey, PointCount, TorqueCurve, RpmAxis, PsValue, TorqueValue FROM EngineCurves";
                        using var reader = cmd.ExecuteReader();
                        while (reader.Read())
                        {
                            var category = Convert.ToInt32(reader.GetInt64(0));
                            var key = Convert.ToUInt32(reader.GetInt64(1)) & 0xFFFF;
                            var count = Convert.ToInt32(reader.GetInt64(2));
                            var curve = (byte[])reader.GetValue(3);
                            var axis = (byte[])reader.GetValue(4);
                            if (curve.Length < 48 || axis.Length < 24) continue;

                            var rpms = new double[count];
                            var kgms = new double[count];
                            for (var i = 0; i < count; i++)
                            {
                                rpms[i] = axis[i] * 100;
                                kgms[i] = (short)((curve[2 * i] << 8) | curve[2 * i + 1]) / 100.0;
                            }
                            _engine[(category, (ushort)key)] = new EngineCurveData(
                                rpms, kgms, Convert.ToInt32(reader.GetInt64(5)),
                                Convert.ToInt32(reader.GetInt64(6)));
                        }
                    }
                }
                catch (SqliteException)
                {
                    // A catalogue built before the engine curves existed: no data, not an
                    // error - the engine's row simply resolves to nothing.
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText =
                        "SELECT Category, PartKey, MassKg, WeightEffect, TorqueMod1, TorqueMod2, TorqueMod3 FROM Parts " +
                        "WHERE Category IN (7,9,14,15,17,19,27,28,29,30) AND (" +
                        "MassKg IS NOT NULL OR WeightEffect IS NOT NULL OR TorqueMod1 IS NOT NULL)";
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        var category = Convert.ToInt32(reader.GetInt64(0));
                        var key = (ushort)(Convert.ToUInt32(reader.GetInt64(1)) & 0xFFFF);
                        if (!reader.IsDBNull(2)) _massKg[(category, key)] = Convert.ToInt32(reader.GetInt64(2));
                        if (!reader.IsDBNull(3)) _weightEffect[(category, key)] = Convert.ToInt32(reader.GetInt64(3));
                        if (!reader.IsDBNull(4))
                            _torqueMods[(category, key)] = (
                                Convert.ToInt32(reader.GetInt64(4)),
                                Convert.ToInt32(reader.GetInt64(5)),
                                Convert.ToInt32(reader.GetInt64(6)));
                    }
                }
            }
            catch (Exception)
            {
                // A broken catalogue must never crash the editor; the spec module
                // degrades to 'no data' and labels itself accordingly.
            }
        }
    }
}