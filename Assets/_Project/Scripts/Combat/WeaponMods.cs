namespace Sweep.Combat
{
    /// <summary>Soort onderdeel dat je op een wapen kunt zetten.</summary>
    public enum AttachmentKind : byte
    {
        None = 0,
        Demper = 1,
        RedDot = 2,
        Camo = 3
    }

    /// <summary>
    /// Wat er op een wapen zit, opgeslagen in ItemStack.Mods (en WeaponState.Mods voor andere spelers):
    /// bits 0-3 = camo (0 = geen), bit 4 = demper, bit 5 = red dot.
    /// </summary>
    public static class WeaponMods
    {
        public const ushort SuppressorBit = 1 << 4;
        public const ushort RedDotBit = 1 << 5;
        public const int CamoCount = 4;

        public static int Camo(ushort mods)
        {
            return mods & 0x0F;
        }

        public static bool HasSuppressor(ushort mods)
        {
            return (mods & SuppressorBit) != 0;
        }

        public static bool HasRedDot(ushort mods)
        {
            return (mods & RedDotBit) != 0;
        }

        public static ushort WithCamo(ushort mods, int camo)
        {
            return (ushort)((mods & ~0x0F) | (camo & 0x0F));
        }

        public static string CamoName(int camo)
        {
            switch (camo)
            {
                case 1: return "Woodland";
                case 2: return "Woestijn";
                case 3: return "Winter";
                case 4: return "Zwart";
                default: return "Geen";
            }
        }

        /// <summary>Korte beschrijving voor de inventory ("Demper, Red dot, camo Woodland").</summary>
        public static string Describe(ushort mods)
        {
            string text = string.Empty;
            if (HasSuppressor(mods))
            {
                text = "Demper";
            }

            if (HasRedDot(mods))
            {
                text += (text.Length > 0 ? ", " : string.Empty) + "Red dot";
            }

            if (Camo(mods) > 0)
            {
                text += (text.Length > 0 ? ", " : string.Empty) + "camo " + CamoName(Camo(mods));
            }

            return text.Length > 0 ? text : "Geen";
        }
    }
}
