# The parts catalogue and how it was extracted

`GT5 Car hack workshop/partscatalogue.db` is generated from Gran Turismo 5's own
data files. It is not read out of a save file and it is not maintained by hand.
This document records what is in the database today, which game data each part of
it came from, how the generator scripts prove they are reading the right revision
of that data, and how to repeat or extend the extraction.

Every row count, column name and value quoted below was read back from the
committed `partscatalogue.db`. Where a figure is *inferred* rather than read back,
it is called out as such.

---

## 1. What the database is

* It lives at `GT5 Car hack workshop/partscatalogue.db`, next to the older
  hand-built `partsdatabase.db`.
* **Committed to git.** Both database files are tracked. (`partsdatabase.db` in
  the repository root is an empty stray file that is git-ignored; the real one is
  the tracked copy in the project folder.)
* **Copied to the build output.** The project file declares
  `<None Update="partscatalogue.db"><CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>`,
  so every build copies the file next to the executable.
* **Read-only at runtime.** The app opens the catalogue with
  `SqliteOpenMode.ReadOnly` and never writes to it. The editor still *writes*
  `partsdatabase.db` (the `CarParts` table behind the Body and Horn drop-downs);
  the catalogue is a separate file and is left alone.
* **The app survives a missing or stale catalogue.** If the file is absent, or if
  it predates a column or table, the reader catches the failure and the affected
  drop-downs simply come back empty; manual hex editing keeps working. Tyre grades
  are the one thing that works either way, because those 15 grades are built into
  the code rather than read from the file.

---

## 2. The schema as it exists today

The database contains seven data tables (plus SQLite's own `sqlite_stat1` /
`sqlite_stat4` bookkeeping tables, created by `ANALYZE`/`PRAGMA optimize` and of no
interest here). Row counts as committed:

| Table | Rows |
|---|---|
| `Parts` | 116,472 |
| `Presets` | 56,185 |
| `EngineCurves` | 1,150 |
| `Cars` | 1,149 |
| `Bodies` | 1,149 |
| `Items` | 215 |
| `Horns` | 62 |

The definitions, verbatim from `sqlite_master`:

```sql
CREATE TABLE Cars  (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL);

CREATE TABLE Items (Category INTEGER NOT NULL, Level INTEGER NOT NULL,
                    Name TEXT NOT NULL, PRIMARY KEY (Category, Level));

CREATE TABLE Parts (Id INTEGER PRIMARY KEY, Category INTEGER NOT NULL,
                    PartKey INTEGER NOT NULL, Level INTEGER NOT NULL,
                    CarId INTEGER NOT NULL REFERENCES Cars(Id),
                    "PartType" INTEGER, "MassKg" INTEGER, "WeightEffect" INTEGER,
                    "TorqueMod1" INTEGER, "TorqueMod2" INTEGER, "TorqueMod3" INTEGER,
                    UNIQUE(Category, PartKey, CarId));

CREATE TABLE Presets (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL,
                      Category INTEGER NOT NULL, PartKey INTEGER NOT NULL);

CREATE TABLE Bodies (Id INTEGER PRIMARY KEY, Code INTEGER NOT NULL, Name TEXT NOT NULL);

CREATE TABLE Horns  (Id INTEGER PRIMARY KEY, Code INTEGER NOT NULL, Name TEXT);

CREATE TABLE "EngineCurves" (
    "Category" INTEGER NOT NULL, "PartKey" INTEGER NOT NULL,
    "PointCount" INTEGER, "TorqueCurve" BLOB, "RpmAxis" BLOB,
    "PsValue" INTEGER, "TorqueValue" INTEGER,
    PRIMARY KEY ("Category", "PartKey"));

CREATE INDEX IX_Parts_Cat ON Parts(Category, Level, CarId);
```

### Column-by-column

**`Parts`** — one row per car's own variant of one part.

| Column | Meaning |
|---|---|
| `Id` | Surrogate key, `INTEGER PRIMARY KEY`. |
| `Category` | The game's part-table id (2 = brakes, 4 = suspension, 13 = engine, …). |
| `PartKey` | The part's 16-bit code as it is stored in the save. For most families this is the row id of the corresponding row in the game's SpecDB part table. |
| `Level` | The part's tier **relative to the car it belongs to** (0 = what the car came with, 1…n = fitted upgrade levels). See the caveat in §7a. |
| `CarId` | The car this variant belongs to (`Cars.Id`). `0` = "generic"/no car, the marker the catalogue already used for car-less rows. |
| `PartType` | *Added later by `tools/patch_part_types.py`.* The part's real game type — the type byte the SpecDB part row carries (e.g. catalyst `{sports=1, racing=2}`). `NULL` when the catalogue cannot resolve it. |
| `MassKg` | *Added later.* Chassis curb mass in kg. Only set on chassis rows (category 7). |
| `WeightEffect` | *Added later.* A lightweight stage's weight effect, per-mille (1000 = ×1.00). Only set on category 9. |
| `TorqueMod1/2/3` | *Added later.* A part's torque modifier on a percent-style scale where 100 = ×1.00. Set on the torque families (14, 15, 17, 19, 27, 28, 29, 30, 31). |

Note that `PartKey` is **not** unique on its own: `UNIQUE` is `(Category, PartKey,
CarId)`, and a generic part key can be shared by many cars. A category's `Parts`
row count can therefore exceed the number of rows in its SpecDB table — for
example category 15 has 3,737 rows but only 2,979 distinct keys, and category 20
has 3,647 rows over 2,529 keys.

**`Cars`** — `Id` (the game's car id) and `Name` (display name, e.g. `180sx X 96`).
`Cars.Id` runs 21…1809; ids below 21 are not cars.

**`Items`** — the game's *name* for a level of a category: `(Category, Level, Name)`,
e.g. `(9, 1, "Stage 1")`. It labels upgrade levels in the drop-downs; level 0 is
usually unnamed (the app shows "Stock").

**`Presets`** — the game's known tunes. `Name` (e.g. `pt_gt5_sun_primera_20v_01`),
`Category`, `PartKey`; one row per part a tune sets. There are 3,085 distinct
tune names.

**`Bodies`** — the game's variant/body list: `Code` (the game's body code) and
`Name` (e.g. `_117_coupe_68`).

**`Horns`** — `Code` (the save's horn code) and `Name` (the game's name; often
`NULL`, as the game does not name every horn).

**`EngineCurves`** — one row per engine part key (category 13). `PointCount` is how
many points of the 24-point axis are used; `TorqueCurve` is the stored 48-byte
curve blob; `RpmAxis` is the stored 24-byte rpm axis; `PsValue` and `TorqueValue`
are the table's own headline figures. The layout of the blobs is in §4.2.

---

## 3. The extraction method in general

The game ships its parameter tables as **Huffman-compressed GTDB tables**. Each
table is a `.dbt` file of fixed-size rows; a sibling `.idi` **label-index file**
gives each row its internal asset name, which is what identifies the car and the
tier.

The workflow is:

1. Obtain the game's data files. The game-data root — the directory holding the
   `specdb` folder with the `.dbt` and `.idi` files — is **supplied by you** and
   passed to the scripts. Nothing here depends on a machine-specific path; the
   scripts default to a built-in location but you should always pass your own.
2. Decode the `.dbt` files with a small **GTDB decoder** (`dbt.py`, which also
   exposes an `.idi` parser). The decoder is not shipped in this repository; it
   lives in a separate scripts folder that you also supply, and the scripts take
   the path to that folder.
3. Rows are keyed by the table's own row id. A SpecDB part table with id `T`
   becomes catalogue rows with `Category = T`, `PartKey = row id`, one `Parts` row
   per car that owns that part.

The scripts in this repository are **additive**: they extend an already-built
catalogue. The program that first created the core tables (`Cars`, `Parts`,
`Items`, `Presets`, `Bodies`, `Horns`) is not in this repository, so §4.1 states
what the data and the keying show rather than quoting script source.

Every script takes the same two optional overrides:

```
--specdb DIR      # the folder holding the decoded SpecDB .dbt/.idi tables
--dbt-src DIR     # the folder holding dbt.py (the GTDB decoder + .idi parser)
```

If omitted, each script falls back to a built-in default path. Override them.

---

## 4. Per-dataset provenance

### 4.1 The core tables (built before the scripts in `tools/`)

These were produced by an earlier generator that is **not present in this
repository**. What is verifiable from the committed data:

* **`Parts`** — the per-category row sets correspond to the game's SpecDB part
  tables, keyed by `(Category = table id, PartKey = table row id)`. This is
  confirmed independently by the two later scripts, which match the catalogue
  back to those tables row-for-row (see §4.2 and the verification section): where
  a family is car-specific, the catalogue's distinct-key count equals the SpecDB
  table's row count (engine 1,150; chassis 1,149; suspension 3,709; gear 3,129;
  natune 2,737; turbine 2,979 distinct keys; clutch 2,529 distinct keys). Rows are
  then multiplied per owning car.
* **`Items`** — the per-level names taken from the same part tables' name fields.
* **`Cars`** — the game's car table (`Id` and display `Name`); ids 21…1809.
* **`Bodies`** — the game's **VARIATION** (variant/body) data; each row is one body
  code and its asset name.
* **`Presets`** — the game's tune preset list (the `pt_gt5_…` names) with each
  tune's `(Category, PartKey)` pairs.
* **`Horns`** — the game's horn table: code plus name.

The *keying* (row id → `PartKey`, `Category` = table id) is the part that matters
for anyone regenerating from a different revision, and it is what the scripts in
§4.2 depend on. The exact file names for the core tables are therefore given at
this level of confidence: the catalogue's structure and counts match those tables,
but the original builder script could not be inspected here.

### 4.2 The columns and table the scripts in `tools/` pin

These four data sets were added on top of the core catalogue. Each carries an
exact byte layout inside a SpecDB row, and each layout is guarded by a checksum
(§5).

#### `PartType` — from the SpecDB part tables (`tools/patch_part_types.py`)

The value written is the row's **type byte** (a raw integer, no scaling). The
location of that byte differs per table, and the set of tables, row sizes and
offsets is fixed in the script:

| SpecDB table (catalogue category) | Row size | Type byte at | Pinned value distribution (type: rows) |
|---|---|---|---|
| BRAKE (2) | 7 | +2 | 0:1147, 1:695 |
| SUSPENSION (4) | 147 | +26 | 0:832, 1:849, 2:890, 4:1138 |
| LIGHTWEIGHT (9) | 6 | +4 | 1:830, 2:855, 3:864, 4:888, 5:901 |
| DRIVETRAIN (11) | 21 | +14 | 0:1111, 1:234 |
| GEAR (12) | 45 | +34 | 0:874, 1:549, 2:572, 3:1134 |
| NATUNE (14) | 14 | +10 | 0:1, 1:857, 2:881, 3:996, 4:1, 5:1 |
| TURBINEKIT (15) | 21 | +10 | 0:386, 1:643, 2:769, 3:771, 4:230, 5:180 |
| COMPUTER (17) | 12 | +8 | 1:860 |
| MUFFLER (19) | 12 | +10 | 0:293, 1:855, 2:858, 3:846 |
| CLUTCH (20) | 8 | +2 | 0:2, 1:812, 2:860, 3:855 |
| FLYWHEEL (21) | 7 | +2 | 1:812, 2:860, 3:855 |
| PROPELLERSHAFT (22) | 8 | +2 | 1:545 |
| LSD (23) | 27 | +2 | 0:907, 1:1136, 2:14 |
| SUPERCHARGER (27) | 9 | +8 | 1:197 |
| INTAKE_MANIFOLD (28) | 10 | +6 | 1:892 |
| EXHAUST_MANIFOLD (29) | 7 | +6 | 1:892 |
| CATALYST (30) | 10 | +6 | 1:859, 2:886 |
| AIR_CLEANER (31) | 7 | +6 | 1:833, 2:875 |
| ENGINE (13) | 116 | +0 | 0:1150 (type constant 0) |
| CHASSIS (7) | 68 | +30 | 0:1149 (type constant 0) |

In the committed catalogue, `PartType` is non-NULL on **41,058** of 116,472 rows.
The families deliberately left NULL are listed in §7b.

#### `MassKg` — from the CHASSIS table (`tools/generate_performance_data.py`)

* Source table: **CHASSIS** (category 7), 1,149 rows × 68 bytes.
* Read as an **unsigned 16-bit big-endian** value at **row offset +6**.
* Unit: **kilograms**, no scaling. The script sanity-checks every row lands in
  350…4500 kg.
* Written onto category-7 `Parts` rows (1,149 non-NULL).

#### `WeightEffect` — from the LIGHTWEIGHT table (`tools/generate_performance_data.py`)

* Source table: **LIGHTWEIGHT** (category 9), 4,338 rows × 6 bytes.
* Read as **u16 big-endian at row offset +0**.
* Unit: **per-mille** — 1000 = ×1.00, so 900 = ×0.90. The script sanity-checks
  500…1000.
* Written onto category-9 `Parts` rows (4,338 non-NULL).

#### `TorqueMod1/2/3` — from the torque families (`tools/generate_performance_data.py`)

Three u16 **big-endian** fields per row, on a **percent-style scale where 100 =
×1.00** (so 106 = ×1.06). The three offsets per table:

| SpecDB table (category) | Row size | Mod1 / Mod2 / Mod3 at | Rows |
|---|---|---|---|
| NATUNE (14) | 14 | +4 / +6 / +8 | 2,737 |
| TURBINEKIT (15) | 21 | +4 / +6 / +8 | 2,979 |
| COMPUTER (17) | 12 | +0 / +2 / +4 | 860 |
| MUFFLER (19) | 12 | +0 / +2 / +4 | 2,852 |
| CATALYST (30) | 10 | +0 / +2 / +4 | 1,745 |
| AIR_CLEANER (31) | 7 | +0 / +2 / +4 | 1,708 |
| INTAKE_MANIFOLD (28) | 10 | +0 / +2 / +4 | 892 |
| EXHAUST_MANIFOLD (29) | 7 | +0 / +2 / +4 | 892 |
| SUPERCHARGER (27) | 9 | +0 / +2 / +4 | 197 |

(The "row size" column is the SpecDB table's, not the catalogue's.) The flat
families carry three equal values; TURBINEKIT and SUPERCHARGER carry a three-value
band. In the catalogue, `TorqueMod1` is non-NULL on 15,620 rows across those nine
categories.

#### `EngineCurves` — from the ENGINE table (`tools/generate_performance_data.py`)

* Source table: **ENGINE** (category 13), 1,150 rows × 116 bytes.
* Per row, the fixed layout is:

| Field | Location | Encoding / scale |
|---|---|---|
| `PsValue` | u16 BE at **+28** | PS, no scaling |
| `TorqueValue` | u16 BE at **+30** | the row's stored peak torque, on the same scale as the curve below (kgf·m × 100); it mostly equals the curve's maximum but not always |
| `TorqueCurve` | **24 × i16 BE** at **+34 … +81** (offset `+34 + 2*j`) | torque in **kgf·m × 100** (so 2310 = 23.10 kgf·m) |
| `RpmAxis` | **24 × u8** at **+88 … +111** | rpm **÷ 100** (so the app displays `axis[j] * 100`) |
| `PointCount` | derived | index of the last non-zero entry in either array, +1 |

The curve and axis are a used prefix followed by zeros, and both zero out
together; the axis is ascending. The script asserts all three of those structural
facts before writing. The app reads the blobs the same way: `rpm = axis[i] * 100`,
`torque_kgm = (i16 BE) / 100`. All 1,150 curve rows belong to category 13.

---

## 5. The safety pattern every script follows

A re-run cannot corrupt the database because every script does the same thing, in
the same order:

1. **Row-count guard.** The catalogue must have exactly `116,472` `Parts` rows
   (the constant `EXPECTED_PARTS_ROWS`) or the script aborts with exit code 3
   unless `--force` is passed. This catches "you pointed it at the wrong file".
2. **Decode and assert, before any write.** Every source table's shape (row count,
   row size) and its **value distribution** (the checksums tabled in §4.2) are
   checked first. Any mismatch — a missing file, a wrong row size, a different
   histogram — aborts with exit code 2 **before a single byte of the catalogue is
   written**.
3. **Update only when different.** The write pass compares each row's stored value
   with the value it would write and updates only rows that actually differ. On a
   second run the scripts report "0 changed / already correct" and leave the file
   logically identical.
4. **One transaction.** All writes happen inside a single `BEGIN IMMEDIATE`
   transaction; there is no half-written state.
5. **A final integrity check.** Each script ends with `PRAGMA integrity_check` and
   raises if it does not report `ok`. The type and performance scripts also do one
   `VACUUM` at the end; the tyre script does `PRAGMA optimize` then `VACUUM`.

**Why the checksums exist.** The type byte and each numeric field live at a fixed
*offset* inside a SpecDB row. If the game data were a different revision — a
different build, a re-issued table — the offsets could still read bytes, but the
wrong ones, and every row would be silently mis-keyed (wrong ownership bits,
wrong mass, wrong torque). The value distribution is an identity proof for the
exact table the offsets were pinned against: if the histogram is not the one that
was recorded, the offsets are not valid for that file, so the script refuses to
write. This is why the distributions are *exact* dictionaries and not ranges.

---

## 6. How to re-run

Run from the repository root, in this order. Each script is idempotent, so
running the whole set again on an already-built catalogue is safe and changes
nothing.

```bash
# 1. (external) build the core catalogue from the game's data files.
#    Not shipped here; see §4.1.

# 2. Add the 15 tyre grades (categories 51 and 52) and their Items rows.
python3 tools/generate_tyres.py "GT5 Car hack workshop/partscatalogue.db"

# 3. Add the PartType column.
python3 tools/patch_part_types.py "GT5 Car hack workshop/partscatalogue.db" \
    --specdb <your-specdb-dir> --dbt-src <your-decoder-dir>

# 4. Add MassKg / WeightEffect / TorqueMod1-3 and the EngineCurves table.
python3 tools/generate_performance_data.py "GT5 Car hack workshop/partscatalogue.db" \
    --specdb <your-specdb-dir> --dbt-src <your-decoder-dir>
```

`generate_tyres.py` takes no game data at all (the 15 grades are baked in) and
defaults to the shipped catalogue when given no argument. Steps 3 and 4 **require**
the two directories; their built-in defaults are for one specific machine and are
not portable, so pass your own.

What they print:

* **`generate_tyres.py`** — a per-category report: `Parts` and `Items` counts for
  categories 51 and 52, a few sample rows, the new totals, and `integrity_check`.
* **`patch_part_types.py`** — one line per typed table: SpecDB row count, the
  offset used, and the checksum it matched, plus the reference parts it decoded as
  evidence; then the `Parts` totals, how many `PartType` cells changed this run,
  how many were already correct, how many stayed NULL, the file size delta, and
  `integrity_check`.
* **`generate_performance_data.py`** — per-table shape and range checks, the
  ENGINE curve structure summary (bad prefixes, non-ascending axes, how many rows'
  peak power matched the stored `PsValue`), then the changed/already-correct cell
  counts, the `EngineCurves` insert/update/same counts, the size delta and
  `integrity_check`.

Steps 3 and 4 both expect the 116,472-row catalogue, which is why step 2 (the 30
tyre rows) runs first.

---

## 7. Caveats a future maintainer must know

**(a) `Level` is car-relative — never key ownership by it.**
`Level` is the part's tier *relative to the car it belongs to*: a stock race car's
factory part is `Level 0`, but that car may genuinely own the part at a non-zero
type ordinal. The game's part-ownership bitmask (the 64-byte `PurchaseBits` block
in the car record) is keyed by the part's **type** — `bit = base[table] + type` —
so `PartType`, not `Level`, is the column that feeds it. The older rule that used
`Level` was wrong in a way that **produced a real collision**: an air cleaner's
`Level 0` maps to base 177 + 0 = bit 177, which is the *same* bit as catalyst base
175 + racing (type 2) = 177. Two different installs cannot share one bit, which is
proof the level-based arithmetic is not the game's rule. Use `PartType`.

**(b) Some families have no table in the extract, so their columns stay NULL.**
Where a part family cannot be resolved, `PartType` is left `NULL` (never written
as 0 — 0 is a legitimate type, used by engine and chassis, and the app
distinguishes the two: `NULL` means "no type known, fall back to `Level`"). The
families that stay NULL in the shipped catalogue are: brake controller (3),
ASCC (5), TCSC (6), racing-modify (8), steer (10), displacement (16), intercooler
(18), bonnet (35), and the two SpecDB tyre tables (24, 25) plus the two tyre
categories added later (51, 52). NOS (26) has no rows at all. The same applies to
the performance columns: displacement and intercooler have no `.dbt` file in the
extract, so their torque modifiers are NULL and a computed curve that uses one is
marked an estimate.

**(c) Tyres are excluded on purpose.** The bytes in the tyre tables are purchase
*positions*, not part types, and tyres are refused at install time anyway, so the
type patch never touches categories 24/25/51/52.

**(d) A stored PS figure is not always the curve's peak.** For each engine row the
table also carries a `PsValue`. Recomputing the peak power from the stored curve
(`PS = torque_kgf·m × rpm / 716.2`) matches `PsValue` to within 1% for about 61% of
the 1,150 rows (about 68% of the rows with a non-zero `PsValue`); most of the rest
are within about 14%, but a small tail differs by much more — the largest
discrepancy found is about 56%. So **computed power is the curve's peak, not a
guaranteed match to the car's stated PS**, and it is an estimate for a tuned car.

**(e) Mass is chassis mass × lightweight effect, and can be a percent or two off.**
`MassKg` is the car's curb mass from the CHASSIS table, and `WeightEffect` is the
fitted lightweight stage's factor (per-mille). Multiplying them reproduces saved
masses (e.g. 940 kg × 0.90 = 846 kg), but the game can apply a further small
factor that is not held in any shipped table, so the computed mass can be off by a
percent or two.

---

## 8. Verification

To confirm an extraction is still good, run these. All are read-only.

```bash
DB="GT5 Car hack workshop/partscatalogue.db"

sqlite3 "$DB" "PRAGMA integrity_check;"                 # expect: ok
sqlite3 "$DB" "SELECT COUNT(*) FROM Parts;"             # expect: 116472
sqlite3 "$DB" "SELECT COUNT(*) FROM EngineCurves;"      # expect: 1150
sqlite3 "$DB" "SELECT SUM(PartType IS NOT NULL) FROM Parts;"   # expect: 41058
```

Known reference values (verified against the committed database):

* Muffler, category 19 key `3965` (`0x0F7D`): `Level 3`, `PartType 3`,
  `TorqueMod1/2/3 = 106/106/106`.
* Catalyst, category 30 key `678` (`0x02A6`): `Level 1`, `PartType 1`,
  `TorqueMod1/2/3 = 102/102/102`.
* Air cleaner, category 31 key `1414` (`0x0586`): `Level 2`, `PartType 2`,
  `TorqueMod1/2/3 = 105/105/105`.
* Suspension, category 4 key `6284` (`0x188C`): `Level 3`, `PartType 4`.
* Engine curve key `2648` (`0x0A58`): `PointCount 14`, `PsValue 170`,
  `TorqueValue 2310`; curve key `2089` (`0x0829`): `PointCount 16`, `PsValue 160`,
  `TorqueValue 1550`. Both blobs are 48 bytes (`TorqueCurve`) and 24 bytes
  (`RpmAxis`).
* Chassis mass, category 7 key `1583` (`Roadster 89`): `MassKg 940`.

Finally, re-running §6 on the committed file should report **0 cells changed** and
`integrity_check: ok` for every script — that is the practical idempotence check.

---

### Files in `tools/`

* `patch_part_types.py` — adds `Parts.PartType` from the SpecDB part tables' type
  bytes (§4.2).
* `generate_performance_data.py` — adds `Parts.MassKg`, `Parts.WeightEffect`,
  `Parts.TorqueMod1/2/3` and the `EngineCurves` table (§4.2).
* `generate_tyres.py` — adds the 15 universal tyre grades to categories 51 and 52;
  needs no game data.
