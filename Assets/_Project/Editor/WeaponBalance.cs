using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Sweep.Combat;
using UnityEngine;

namespace Sweep.EditorTools
{
    /// <summary>
    /// Wapen-balans in één tabel: Assets/_Project/Weapons/WapenBalans.csv (puntkomma's, opent ook in Excel).
    /// Pas getallen aan en doe Sweep > Build Play-Test Map: de waarden gaan dan in de wapens.
    /// Bestaat het bestand nog niet, dan wordt het gemaakt met de huidige waarden.
    /// </summary>
    public static class WeaponBalance
    {
        public const string Path = "Assets/_Project/Weapons/WapenBalans.csv";

        private struct Column
        {
            public string Name;
            public string Help;
            public System.Func<WeaponDefinition, float> Get;
            public System.Action<WeaponDefinition, float> Set;
        }

        private static readonly Column[] Columns =
        {
            C("schade", "schade per kogel op de borst", w => w.Damage, (w, v) => w.Damage = v),
            C("hoofd_x", "factor hoofd", w => w.HeadMultiplier, (w, v) => w.HeadMultiplier = v),
            C("buik_x", "factor buik", w => w.StomachMultiplier, (w, v) => w.StomachMultiplier = v),
            C("arm_x", "factor armen", w => w.ArmMultiplier, (w, v) => w.ArmMultiplier = v),
            C("been_x", "factor benen", w => w.LimbMultiplier, (w, v) => w.LimbMultiplier = v),
            C("schoten_per_minuut", "vuursnelheid", w => w.RoundsPerMinute, (w, v) => w.RoundsPerMinute = v),
            C("magazijn", "kogels in standaard magazijn", w => w.MagazineSize, (w, v) => w.MagazineSize = Mathf.RoundToInt(v)),
            C("reload_s", "reloadtijd (seconden)", w => w.ReloadTime, (w, v) => w.ReloadTime = v),
            C("reload_leeg_s", "reloadtijd leeg magazijn", w => w.ReloadEmptyTime, (w, v) => w.ReloadEmptyTime = v),
            C("kogelsnelheid", "m/s", w => w.MuzzleVelocity, (w, v) => w.MuzzleVelocity = v),
            C("luchtweerstand", "hoe snel de kogel afremt (hoger = minder bereik)", w => w.Drag, (w, v) => w.Drag = v),
            C("max_vliegtijd_s", "kogel verdwijnt na zoveel seconden (bepaalt max bereik)", w => w.MaxLifetime, (w, v) => w.MaxLifetime = v),
            C("spreiding_heup", "graden", w => w.HipSpread, (w, v) => w.HipSpread = v),
            C("spreiding_richten", "graden", w => w.AimSpread, (w, v) => w.AimSpread = v),
            C("terugslag_omhoog", "graden per schot", w => w.RecoilPitch, (w, v) => w.RecoilPitch = v),
            C("terugslag_opzij", "graden per schot (willekeurig links/rechts)", w => w.RecoilYaw, (w, v) => w.RecoilYaw = v),
            C("zoom_richten", "horizontale kijkhoek bij richten (lager = meer zoom)", w => w.AimHorizontalFov, (w, v) => w.AimHorizontalFov = v),
        };

        private static Column C(string name, string help, System.Func<WeaponDefinition, float> get, System.Action<WeaponDefinition, float> set)
        {
            return new Column { Name = name, Help = help, Get = get, Set = set };
        }

        private static Dictionary<string, Dictionary<string, float>> table;

        /// <summary>Waarden uit de tabel op dit wapen zetten (en ontbrekende rijen aanvullen).</summary>
        public static void Apply(string weaponName, WeaponDefinition weapon)
        {
            table = Read();
            if (table.TryGetValue(weaponName, out Dictionary<string, float> row))
            {
                foreach (Column column in Columns)
                {
                    if (row.TryGetValue(column.Name, out float value))
                    {
                        column.Set(weapon, value);
                    }
                }
            }
            else
            {
                row = new Dictionary<string, float>();
                foreach (Column column in Columns)
                {
                    row[column.Name] = column.Get(weapon);
                }

                table[weaponName] = row;
                Write(table);
            }
        }

        private static Dictionary<string, Dictionary<string, float>> Read()
        {
            Dictionary<string, Dictionary<string, float>> result = new Dictionary<string, Dictionary<string, float>>();
            if (!File.Exists(Path))
            {
                return result;
            }

            string[] lines = File.ReadAllLines(Path);
            string[] header = null;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#"))
                {
                    continue;
                }

                string[] cells = line.Split(';');
                if (header == null)
                {
                    header = cells;
                    continue;
                }

                Dictionary<string, float> row = new Dictionary<string, float>();
                for (int i = 1; i < cells.Length && i < header.Length; i++)
                {
                    string text = cells[i].Trim().Replace(',', '.');
                    if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                    {
                        row[header[i].Trim()] = value;
                    }
                    else if (text.Length > 0)
                    {
                        Debug.LogWarning("[Sweep] WapenBalans.csv: '" + cells[i] + "' is geen getal (" + cells[0] + " / " + header[i] + ")");
                    }
                }

                result[cells[0].Trim()] = row;
            }

            return result;
        }

        private static void Write(Dictionary<string, Dictionary<string, float>> rows)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("# Wapen-balans van Sweep. Pas getallen aan (komma of punt mag) en doe Sweep > Build Play-Test Map.");
            foreach (Column column in Columns)
            {
                text.AppendLine("# " + column.Name + ": " + column.Help);
            }

            text.Append("wapen");
            foreach (Column column in Columns)
            {
                text.Append(';').Append(column.Name);
            }

            text.AppendLine();
            foreach (KeyValuePair<string, Dictionary<string, float>> pair in rows)
            {
                text.Append(pair.Key);
                foreach (Column column in Columns)
                {
                    pair.Value.TryGetValue(column.Name, out float value);
                    text.Append(';').Append(value.ToString("0.###", CultureInfo.GetCultureInfo("nl-NL")));
                }

                text.AppendLine();
            }

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            File.WriteAllText(Path, text.ToString(), new UTF8Encoding(true));
        }
    }
}
