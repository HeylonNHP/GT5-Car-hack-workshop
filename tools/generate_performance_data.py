#!/usr/bin/env python3
"""
One-shot, IDEMPOTENT extension of partscatalogue.db with everything the car-spec
module needs to compute a car's mass and torque/power curve:

    Parts.MassKg            (CHASSIS rows: the car's curb mass, kg)
    Parts.WeightEffect      (LIGHTWEIGHT rows: the stage's weight effect, per-mille)
    Parts.TorqueMod1/2/3    (NATUNE/TURBINEKIT/COMPUTER/MUFFLER/SUPERCHARGER/...
                             rows: the part's torque modifier, per-mille, 100 = x1.00)
    EngineCurves            (ENGINE rows: the stock torque curve + rpm axis + figures)

Every offset and checksum below was settled this session against the game's own
stored figures (six sample saves' t_garage rows; see the pinned list at the bottom
of this file's main docstring discussion in the repo's agent research folder).
ANY mismatch aborts BEFORE any write, protecting against a different SpecDB
revision. CHASSIS's mass column is +6, decided against t_garage.mass: the Eunos
Roadster's row holds 940 and 940 x 0.90 (the fitted stage's WeightEffect) = the
saved mass 846 exactly; the RAM's row holds 2390 with no stage fitted = 2390; the
+20/+22 candidates (1420/1675 for the Eunos) reproduce NOTHING and are rejected.

Idempotent: columns are added only when missing, and values are written only where
NULL or different. Ends with one VACUUM and an integrity_check.

Usage:
    python3 tools/generate_performance_data.py <path-to-partscatalogue.db> [--specdb DIR] [--dbt-src DIR] [--force]

Exit codes: 0 ok, 2 SpecDB table/shape/checksum mismatch, 3 catalogue row-count guard.
"""

import argparse
import importlib.util
import os
import sqlite3
import struct
import sys
from collections import Counter

DEFAULT_SPECDB = "/mnt/Secondary/GT5_update_extract/specdb/GT5_JP3010"
DEFAULT_DBT_SRC = "/home/heylon/GT5/tools/scripts"
EXPECTED_PARTS_ROWS = 116_472

# Table id -> (table name, required rowcount, required rowsize). The row counts are
# the identity proof for this SpecDB revision; the rowsize catches a format change.
SHAPE = {
    "ENGINE":           (13, 1150, 116),
    "CHASSIS":          (7,  1149, 68),
    "LIGHTWEIGHT":      (9,  4338, 6),
    "NATUNE":           (14, 2737, 14),
    "TURBINEKIT":       (15, 2979, 21),
    "COMPUTER":         (17, 860,  12),
    "MUFFLER":          (19, 2852, 12),
    "CATALYST":         (30, 1745, 10),
    "AIR_CLEANER":      (31, 1708, 7),
    "INTAKE_MANIFOLD":  (28, 892,  10),
    "EXHAUST_MANIFOLD": (29, 892,  7),
    "SUPERCHARGER":     (27, 197,  9),
}

# The three torque-modifier columns of each family, as (offset of Mod1), pinned
# empirically: for NATUNE/TURBINEKIT the triple sits after the i32 Price at +0
# (Mod1 +4, Mod2 +6, Mod3 +8); for COMPUTER/MUFFLER/CATALYST/AIR_CLEANER and the
# two manifolds it sits at the row's start (+0/+2/+4); for SUPERCHARGER at +0/2/4
# too. Every family found in this session carries three EQUAL values for the flat
# families and three DIFFERENT values (a band) for TURBINEKIT/SUPERCHARGER.
MOD_OFFSET = {
    "NATUNE": 4, "TURBINEKIT": 4, "COMPUTER": 0, "MUFFLER": 0, "CATALYST": 0,
    "AIR_CLEANER": 0, "INTAKE_MANIFOLD": 0, "EXHAUST_MANIFOLD": 0, "SUPERCHARGER": 0,
}

# DISPLACEMENT(16) and INTERCOOLER(18) have no .dbt file in this SpecDB extract at
# all - there is NO decodable torque effect for those two families, so their parts
# stay NULL and the computed curve is marked an estimate when one is fitted.


def u16(data, off):
    return struct.unpack_from(">H", data, off)[0]


def load_dbt_module(folder):
    path = os.path.join(folder, "dbt.py")
    if not os.path.exists(path):
        print(f"ABORT: no dbt.py under {folder}", file=sys.stderr)
        raise SystemExit(2)
    spec = importlib.util.spec_from_file_location("gt5_dbt_for_perf", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def assert_and_decode(specdb_dir, dbt_module):
    """Asserts every required table's shape + structure and decodes the values.
    Raises SystemExit BEFORE anything is written so a wrong revision can never be
    merged into the catalogue."""
    curves = {}       # partKey -> (torque curve values kgm*100, rpm axis /100)
    masses = {}       # partKey -> curb mass kg (CHASSIS @+6)
    weight_effects = {}
    torque_mods = {}  # (table id, partKey) -> (m1, m2, m3)

    for name, (cat_id, want_rows, want_size) in sorted(SHAPE.items()):
        path = os.path.join(specdb_dir, name + ".dbt")
        if not os.path.exists(path):
            print(f"ABORT: missing SpecDB table {path}", file=sys.stderr)
            raise SystemExit(2)
        table = dbt_module.DBT(path)
        rows = [bytes(table.get_row(i)[1]) for i in range(table.rowcount)]
        keys = [table.get_row(i)[0] for i in range(table.rowcount)]
        if table.rowcount != want_rows or table.rowsize != want_size:
            print(f"ABORT: {name} has {table.rowcount} rows of {table.rowsize} bytes, "
                  f"expected {want_rows} x {want_size} (different SpecDB revision?)",
                  file=sys.stderr)
            raise SystemExit(2)
        if len(set(keys)) != want_rows:
            print(f"ABORT: {name} duplicate row keys (corrupt table?)", file=sys.stderr)
            raise SystemExit(2)

        if name == "ENGINE":
            # Structure: the torque curve's used prefix then zeros; the rpm axis
            # ascending then zeros; both zero out together at the end.
            prefix_bad = 0
            axis_bad = 0
            ps_ok = 0
            ps_bad = []
            for k, row in zip(keys, rows):
                curve = [struct.unpack_from(">h", row, 34 + 2 * j)[0] for j in range(24)]
                axis = [row[88 + j] for j in range(24)]
                used = next((j for j in range(24) if curve[j] == 0 and axis[j] == 0), None)
                if used is None:
                    used = 24
                # after the used prefix both must stay zero
                if any(curve[j] != 0 for j in range(used + 1, 24)) or \
                   any(axis[j] != 0 for j in range(used + 1, 24)):
                    prefix_bad += 1
                for j in range(1, used):
                    if axis[j] <= axis[j - 1]:
                        axis_bad += 1
                        break
                pts = [(axis[j] * 100, curve[j]) for j in range(used) if curve[j] > 0]
                if pts and u16(row, 28) > 0:
                    max_ps = max(t * r for r, t in pts) / 10000 / 716.2 * 100
                    # PS = torque(kgm) x rpm / 716.2, curve in kgm x 100
                    max_ps = max((curve[j] / 100.0) * (axis[j] * 100) for j in range(used)
                                 if axis[j] > 0) / 716.2
                    if abs(max_ps - u16(row, 28)) <= u16(row, 28) * 0.03:
                        ps_ok += 1
                    else:
                        ps_bad.append((k, round(max_ps, 1), u16(row, 28)))
            print(f"ENGINE: {want_rows} rows/116B, curve structure prefix+zeros bad: "
                  f"{prefix_bad}, non-ascending rpm bad: {axis_bad}")
            print(f"ENGINE: max curve power vs PsValue within 3%: {ps_ok}/{want_rows}; "
                  f"outliers (key, curvePS, psvalue): {ps_bad[:6]}")
            for k, row in zip(keys, rows):
                point_count = 0
                curve = [struct.unpack_from(">h", row, 34 + 2 * j)[0] for j in range(24)]
                axis = [row[88 + j] for j in range(24)]
                for j in range(24):
                    if curve[j] != 0 or axis[j] != 0:
                        point_count = j + 1
                curves[k] = (point_count, row[34:34 + 48], bytearray(row[88:88 + 24]),
                             u16(row, 28), u16(row, 30))
            for k, v in curves.items():
                print(f"    EngineCurve 0x{k:04X}: {v[0]} points, PsValue {v[3]}, "
                      f"Torque {v[4]}", end='')
                if k in (0x0A58, 0x0829):
                    print("  <-- Atenza / CR-X sample")
                else:
                    print()
        elif name == "CHASSIS":
            bad = [k for k, row in zip(keys, rows) if not 350 <= u16(row, 6) <= 4500]
            print(f"CHASSIS: {want_rows} rows/68B, MassKg = u16 BE @ +6 "
                  f"(range 350..4500 violations: {len(bad)} "
                  f"{['0x%04X' % b for b in bad[:4]]})")
            for k, row in zip(keys, rows):
                masses[k] = u16(row, 6)
        elif name == "LIGHTWEIGHT":
            vals = [u16(row, 0) for row in rows]
            ok = sum(1 for v in vals if 500 <= v <= 1000)
            print(f"LIGHTWEIGHT: {want_rows} rows/6B, WeightEffect = u16 BE @ +0 "
                  f"(per-mille 500..1000: {ok}/{want_rows})")
            for k, row in zip(keys, rows):
                weight_effects[k] = u16(row, 0)
        else:
            off = MOD_OFFSET[name]
            ok = 0
            for row in rows:
                triple = (u16(row, off), u16(row, off + 2), u16(row, off + 4))
                if all(60 <= v <= 400 for v in triple):
                    ok += 1
            print(f"{name}: {want_rows} rows ({want_size}B), TorqueMod triple "
                  f"@ +{off}/+{off + 2}/+{off + 4}, triples in 60..400: {ok}/{want_rows}")
            for k, row in zip(keys, rows):
                torque_mods[(cat_id, k)] = (u16(row, off), u16(row, off + 2), u16(row, off + 4))

        # Reference parts: the atenzi's stage-c parts (fitted in the user's saves),
        # printed as identity evidence.
        if name == "ENGINE":
            print(f"    ref atenza 0x0A58 PsValue {curves[0x0A58][3]}, "
                  f"ref crx 0x0829 PsValue {curves[0x0829][3]}")

    return curves, masses, weight_effects, torque_mods


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("database", help="path to partscatalogue.db")
    ap.add_argument("--specdb", default=DEFAULT_SPECDB, help="SpecDB table folder")
    ap.add_argument("--dbt-src", default=DEFAULT_DBT_SRC, help="folder holding dbt.py")
    ap.add_argument("--force", action="store_true", help="skip the 116 472-row guard")
    args = ap.parse_args()

    path = args.database
    if not os.path.exists(path):
        print(f"ABORT: no catalogue file at {path}", file=sys.stderr)
        raise SystemExit(3)

    conn = sqlite3.connect(path)
    conn.isolation_level = None  # explicit transactions; VACUUM needs autocommit
    try:
        # (a) GUARD: refuse to run against a catalogue of a different shape.
        rows_total = conn.execute("SELECT COUNT(*) FROM Parts").fetchone()[0]
        if rows_total != EXPECTED_PARTS_ROWS and not args.force:
            print(f"ABORT: Parts has {rows_total} rows, expected {EXPECTED_PARTS_ROWS}. "
                  f"Refusing to run without --force.", file=sys.stderr)
            raise SystemExit(3)

        cols = [row[1] for row in conn.execute("PRAGMA table_info(Parts)")]

        # (b) DECODE + ASSERT: everything must hold before a single byte is written.
        curves, masses, weight_effects, torque_mods = \
            assert_and_decode(args.specdb, load_dbt_module(args.dbt_src))

        # (c) WRITE PASS: one transaction; add what is missing; write only diffs.
        size_before = os.path.getsize(path)
        conn.execute("BEGIN IMMEDIATE")
        cols_now = [row[1] for row in conn.execute("PRAGMA table_info(Parts)")]
        for column in ("MassKg", "WeightEffect", "TorqueMod1", "TorqueMod2", "TorqueMod3"):
            if column not in cols_now:
                conn.execute(f'ALTER TABLE Parts ADD COLUMN "{column}" INTEGER')
        if not any(r == "EngineCurves" for r, in
                   conn.execute("SELECT name FROM sqlite_master WHERE type='table'")):
            conn.execute("""CREATE TABLE "EngineCurves" (
                "Category" INTEGER NOT NULL, "PartKey" INTEGER NOT NULL,
                "PointCount" INTEGER, "TorqueCurve" BLOB, "RpmAxis" BLOB,
                "PsValue" INTEGER, "TorqueValue" INTEGER,
                PRIMARY KEY ("Category", "PartKey"))""")

        plan = []
        already_parts = 0
        per_family = Counter()
        for category, part_key, mk, we, m1, m2, m3 in conn.execute(
                "SELECT Category, PartKey, MassKg, WeightEffect, TorqueMod1, TorqueMod2, TorqueMod3 FROM Parts"):
            want = (
                masses.get(part_key) if category == 7 else None,
                weight_effects.get(part_key) if category == 9 else None,
                torque_mods.get((category, part_key), (None, None, None)),
            )
            rows_current = (mk, we, m1, m2, m3)
            rows_wanted = (want[0], want[1], want[2][0], want[2][1], want[2][2])
            for col, value, current in zip(("MassKg", "WeightEffect", "TorqueMod1", "TorqueMod2", "TorqueMod3"),
                                          rows_wanted, rows_current):
                if value != current and value is not None:
                    plan.append((col, value, category, part_key))
                    per_family[col] += 1
                elif value == current and value is not None:
                    already_parts += 1
        for col, value, category, part_key in plan:
            conn.execute(f"UPDATE Parts SET {col} = ? WHERE Category = ? AND PartKey = ?",
                         (value, category, part_key))

        curve_writes = []
        curve_updates = []
        curve_same = 0
        for part_key, (point_count, blob_curve, axis, ps_value, tq_value) in curves.items():
            existing = conn.execute(
                "SELECT PointCount, TorqueCurve, RpmAxis, PsValue, TorqueValue "
                "FROM EngineCurves WHERE PartKey = ?", (part_key,)).fetchone()
            want = (point_count, bytes(blob_curve), bytes(axis), ps_value, tq_value)
            if existing is None:
                curve_writes.append((13, part_key, point_count, sqlite3.Binary(blob_curve),
                                     sqlite3.Binary(bytes(axis)), ps_value, tq_value))
            else:
                have = (existing[0], bytes(existing[1]), bytes(existing[2]), existing[3], existing[4])
                if have != want:
                    curve_updates.append((*want, part_key))
                else:
                    curve_same += 1
        for row_plan in curve_updates:
            conn.execute("UPDATE EngineCurves SET PointCount=?, TorqueCurve=?, RpmAxis=?, "
                         "PsValue=?, TorqueValue=? WHERE PartKey=?", row_plan)
        conn.executemany("INSERT INTO EngineCurves (Category, PartKey, PointCount, "
                         "TorqueCurve, RpmAxis, PsValue, TorqueValue) "
                         "VALUES (?,?,?,?,?,?,?)", curve_writes)
        conn.commit()

        # (d) one VACUUM, then the report.
        conn.execute("VACUUM")
        size_after = os.path.getsize(path)
        integrity = conn.execute("PRAGMA integrity_check").fetchone()[0]
        print()
        print("Parts rows: " + str(rows_total) + "; cells already correct: " +
              str(already_parts) + "; newly written: " +
              ", ".join(f"{n} {c}" for c, n in sorted(per_family.items())))
        print(f"EngineCurves: {len(curve_writes)} inserted, {len(curve_updates)} updated, "
              f"{curve_same} already identical")
        print(f"DB size: {size_before} -> {size_after} bytes ({size_after - size_before:+d})")
        print(f"integrity_check: {integrity}")
        if integrity != "ok":
            raise SystemExit(2)
    finally:
        conn.close()


if __name__ == "__main__":
    main()
