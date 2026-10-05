using System;
using System.IO;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace GT5_Car_hack_workshop.Performance
{
    /// <summary>The game's own stored figures for one car, read back from the save.</summary>
    /// <param name="CarCode">The car's variation id, as stored.</param>
    /// <param name="Power">Max power as the game computed it (PS).</param>
    /// <param name="PowerRpm">Rpm the game reports for Max power.</param>
    /// <param name="Pp">The game's Performance Points (cosmetic read-back only).</param>
    /// <param name="Mass">Weight as the game computed it (kg).</param>
    public sealed record StoredGarageFigures(long CarCode, int Power, int PowerRpm, int Pp, int Mass);

    /// <summary>
    /// Reads the current car's stored figures from the SQLite database embedded inside
    /// the save (the game's table <c>t_garage</c>).
    ///
    /// The embedded container does not sit on a 1024-byte boundary in the save, so
    /// <see cref="EmbeddedSqliteDb"/> cannot be pointed at it. Instead this slices the
    /// bytes from the container header to the end of the file, writes them to a temp
    /// file, opens it READ-ONLY with Microsoft.Data.Sqlite, and deletes the file again.
    /// The save bytes themselves are never written here.
    ///
    /// The current car's row is found by matching the parked record's own field values
    /// (its chassis key at +204, engine key at +208 - the same struct the live record
    /// uses) against the keys this editor read from the live record.
    ///
    /// Returns null on any failure, so callers show nothing rather than something wrong.
    /// </summary>
    public static class SaveGarageReader
    {
        /// <summary>The saved figures of the current car, or null when unreadable.</summary>
        public static StoredGarageFigures? Read(byte[]? save, ushort chassisKey, ushort engineKey)
        {
            if (save is null || save.Length < 100) return null;

            string? tempPath = null;
            try
            {
                var start = IndexOf(save, "SQLite format 3\0"u8);
                if (start < 0) return null;

                tempPath = Path.Combine(Path.GetTempPath(),
                    "gt5-garage-" + Guid.NewGuid().ToString("N") + ".sqlite");
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(save, start, save.Length - start);
                }

                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = tempPath,
                    Mode = SqliteOpenMode.ReadOnly
                }.ToString());
                conn.Open();

                using var cmd = conn.CreateCommand();
                cmd.CommandText =
                    "SELECT car_code, power, power_rpm, pp, mass, carparameter FROM t_garage ORDER BY garage_id";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.IsDBNull(5)) continue;
                    var blob = (byte[])reader.GetValue(5);
                    if (blob.Length < 244) continue;

                    var bChs = (ushort)(((blob[204] << 8) | blob[205]) & 0xFFFF);
                    var bEng = (ushort)(((blob[208] << 8) | blob[209]) & 0xFFFF);
                    if (bChs != chassisKey || bEng != engineKey) continue;

                    var rpm = 0;
                    try
                    {
                        if (!reader.IsDBNull(2)) rpm = int.Parse(reader.GetValue(2).ToString() ?? "0", CultureInfo.InvariantCulture);
                    }
                    catch (Exception)
                    {
                        rpm = 0;
                    }

                    return new StoredGarageFigures(
                        reader.GetInt64(0),
                        reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetInt64(1)),
                        rpm,
                        reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetInt64(3)),
                        reader.IsDBNull(4) ? 0 : Convert.ToInt32(reader.GetInt64(4)));
                }

                return null;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (tempPath is not null)
                    try { File.Delete(tempPath); } catch (Exception) { /* best effort */ }
            }
        }

        private static int IndexOf(byte[] haystack, ReadOnlySpan<byte> pattern)
        {
            for (var i = 0; i <= haystack.Length - pattern.Length; i++)
            {
                var ok = true;
                for (var j = 0; j < pattern.Length; j++)
                    if (haystack[i + j] != pattern[j]) { ok = false; break; }
                if (ok) return i;
            }
            return -1;
        }
    }
}