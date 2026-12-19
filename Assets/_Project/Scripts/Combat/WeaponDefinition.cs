using UnityEngine;

namespace Sweep.Combat
{
    public enum WeaponSlot
    {
        Primary = 1,
        Secondary = 2
    }

    public enum FireMode
    {
        Automatic,
        SemiAutomatic,
        BoltAction
    }

    public enum ReloadStyle
    {
        /// <summary>Magazijn eruit, nieuw erin; leeg = ook de grendel/slede.</summary>
        Magazine,
        /// <summary>Grendel open, kogels er één voor één in, grendel dicht (M24).</summary>
        SingleRounds
    }

    public enum WeaponSoundId : byte
    {
        None = 0,
        Cycle = 1,
        Dry = 2,
        MagOut = 3,
        MagIn = 4,
        BoltPull = 5,
        RoundIn = 6
    }

    public enum AmmoType
    {
        None = 0,
        Rifle762 = 1,
        Pistol9mm = 2,
        Sniper308 = 3
    }

    [CreateAssetMenu(fileName = "Weapon", menuName = "Sweep/Weapon Definition")]
    public sealed class WeaponDefinition : ScriptableObject
    {
        [Header("Algemeen")]
        public byte Id;
        public string DisplayName = "Wapen";
        public WeaponSlot Slot = WeaponSlot.Primary;
        public AmmoType Ammo = AmmoType.Rifle762;

        [Header("Vuren")]
        public FireMode Mode = FireMode.Automatic;
        public float RoundsPerMinute = 600f;
        public int MagazineSize = 30;
        [Tooltip("Tactische reload: er zit nog een kogel in.")]
        public float ReloadTime = 2.4f;
        [Tooltip("Lege reload: langer, met grendel of slede.")]
        public float ReloadEmptyTime = 3.1f;
        public ReloadStyle Reload = ReloadStyle.Magazine;
        [Tooltip("Bij een tactische reload past er één extra kogel in (in de kamer).")]
        public bool ChamberRound = true;

        [Header("Ballistiek")]
        public float MuzzleVelocity = 715f;
        public float Drag = 0.05f;
        public float MaxLifetime = 3f;

        [Header("Schade")]
        public float Damage = 34f;
        public float HeadMultiplier = 2.5f;
        public float LimbMultiplier = 0.65f;
        [Tooltip("Schade-factor voor de buik (borst = 1).")]
        public float StomachMultiplier = 0.9f;
        [Tooltip("Schade-factor voor de armen.")]
        public float ArmMultiplier = 0.55f;

        [Header("Onderdelen")]
        [Tooltip("Kan er een demper op?")]
        public bool AllowSuppressor;
        [Tooltip("Kan er een red dot op?")]
        public bool AllowRedDot;
        [Tooltip("Kan er een 4x scope op?")]
        public bool AllowScope;

        [Header("Slijtage")]
        [Tooltip("Hoeveel staat (van 1000) een schot kost. 1 = na 1000 schoten kapot.")]
        public int WearPerShot = 1;
        [Tooltip("Kans per schot dat het wapen klemt als het helemaal versleten is (onder 50% loopt het op).")]
        public float JamChanceWorn = 0.12f;

        [Header("Nauwkeurigheid (graden)")]
        public float HipSpread = 2.5f;
        public float AimSpread = 0.3f;
        public float MoveSpreadBonus = 1.5f;

        [Header("Terugslag (graden)")]
        public float RecoilPitch = 1.2f;
        public float RecoilYaw = 0.45f;
        public float RecoilKick = 0.05f;

        [Header("Richten")]
        public float AimHorizontalFov = 70f;
        public bool Scoped;
        public float AimDistance = 0.16f;

        [Header("Visueel")]
        public GameObject VisualPrefab;
        public Vector3 HipPosition = new Vector3(0.14f, -0.175f, 0.23f);

        [Header("Handen (wapen-ruimte: X rechts, Y omhoog, Z vooruit)")]
        public AnimationClip HoldPose;
        [Tooltip("Gebruik de FPS-armen uit het M4-pack (armen + animaties) in plaats van het hele lichaam.")]
        public bool UseFpsArms;
        [Tooltip("FPS-armen: alleen de rechterhand (linkerarm uit beeld), voor wapens zonder eigen animaties.")]
        public bool OneHanded;
        [Tooltip("FPS-armen: pistool-houding (beide handen om het pistool, eigen draw/reload). PoseHipOffset/Rotation = plek van de greep in camera-ruimte.")]
        public bool PistolStance;
        [Tooltip("Pistool: linkerhand t.o.v. de rechterhand (wapen-ruimte: X rechts, Y omhoog, Z vooruit).")]
        public Vector3 PistolLeftOffset = new Vector3(-0.035f, -0.03f, 0f);
        [Tooltip("Pistool: extra draaiing van de linkerhand (graden, wapen-ruimte).")]
        public Vector3 PistolLeftRotation;
        [Tooltip("Pistool: armen (schouders) naar voren/omlaag schuiven zodat de handen het pistool op armlengte halen (camera-ruimte).")]
        public Vector3 PistolArmsOffset = new Vector3(0.02f, -0.1f, 0.08f);
        [Tooltip("Pistool: armen extra verschuiven bij richten (naar het midden), zodat de hand het pistool tot de zichtlijn kan brengen.")]
        public Vector3 PistolAimArmsShift = new Vector3(-0.1f, 0.06f, 0f);
        public Vector3 PoseGripOffset;
        public Vector3 PoseRotationOffset;
        public bool PoseFromRightHand;
        public Vector3 AimOffset;
        public Vector3 PoseHipRotation = new Vector3(9f, 11f, -3f);
        [Tooltip("Extra verschuiving van het wapen als je niet richt (meter, view-ruimte: rechts, omhoog, vooruit). Zo staat het wapen rechtsonder en niet midden in beeld.")]
        public Vector3 PoseHipOffset = new Vector3(0.06f, -0.055f, -0.01f);
        [Tooltip("Reload: extra verschuiving van het wapen (view-ruimte) zodat het magazijn en je linkerhand in beeld komen.")]
        public Vector3 ReloadPoseOffset = new Vector3(-0.03f, 0.01f, 0.02f);
        [Tooltip("Reload: kanteling van het wapen (pitch, yaw, roll), om de greep.")]
        public Vector3 ReloadPoseRotation = new Vector3(-10f, -8f, 45f);
        public float BodyYaw = 30f;
        public float ShoulderDrop = 0.15f;
        [Range(0.5f, 1f)] public float ArmReach = 0.9f;
        public Vector3 RightWristOffset = new Vector3(0.03f, 0.02f, -0.08f);
        public Vector3 RightFingers = new Vector3(-0.25f, -0.45f, 0.85f);
        public Vector3 RightThumbSide = new Vector3(0f, 1f, 0.35f);
        [Range(0f, 1f)] public float RightCurl = 0.85f;
        public Vector3 LeftWristOffset = new Vector3(-0.04f, -0.05f, -0.05f);
        public Vector3 LeftFingers = new Vector3(0.55f, 0.35f, 0.75f);
        public Vector3 LeftThumbSide = new Vector3(0.3f, 0.2f, 1f);
        [Range(0f, 1f)] public float LeftCurl = 0.75f;

        [Header("Geluid")]
        public AudioClip FireSound;
        [Tooltip("Meerdere schoten: elke keer een willekeurige, zodat het niet als een machine klinkt.")]
        public AudioClip[] FireVariants;
        public AudioClip ReloadSound;
        public AudioClip CycleSound;
        public AudioClip DrySound;
        public AudioClip MagOutSound;
        public AudioClip MagInSound;
        [Tooltip("Grendel/slede naar achter en los (lege reload).")]
        public AudioClip BoltPullSound;
        [Tooltip("Eén kogel erin (M24).")]
        public AudioClip RoundInSound;

        public AudioClip RandomFireSound()
        {
            if (FireVariants != null && FireVariants.Length > 0)
            {
                AudioClip clip = FireVariants[Random.Range(0, FireVariants.Length)];
                if (clip != null)
                {
                    return clip;
                }
            }

            return FireSound;
        }

        /// <summary>Geluid bij een id, zodat andere spelers hetzelfde horen (via een RPC).</summary>
        public AudioClip Sound(WeaponSoundId id)
        {
            switch (id)
            {
                case WeaponSoundId.Cycle: return CycleSound;
                case WeaponSoundId.Dry: return DrySound;
                case WeaponSoundId.MagOut: return MagOutSound;
                case WeaponSoundId.MagIn: return MagInSound;
                case WeaponSoundId.BoltPull: return BoltPullSound;
                case WeaponSoundId.RoundIn: return RoundInSound;
                default: return null;
            }
        }

        public WeaponSoundId IdOf(AudioClip clip)
        {
            for (WeaponSoundId id = WeaponSoundId.Cycle; id <= WeaponSoundId.RoundIn; id++)
            {
                if (clip != null && Sound(id) == clip)
                {
                    return id;
                }
            }

            return WeaponSoundId.None;
        }

        public float FireInterval => 60f / Mathf.Max(1f, RoundsPerMinute);

        /// <summary>Hoe lang een reload duurt vanaf dit aantal kogels in het magazijn.</summary>
        public float ReloadDuration(int roundsInMagazine)
        {
            return roundsInMagazine > 0 ? ReloadTime : Mathf.Max(ReloadTime, ReloadEmptyTime);
        }

        /// <summary>
        /// Magazijn wisselen. Leeg = ook de grendel/slede trekken. Geen oud magazijn of het oude laten vallen
        /// (2x R) is sneller, want je hoeft het niet weg te stoppen.
        /// </summary>
        public float MagazineSwapDuration(bool hasOldMagazine, bool empty, bool drop)
        {
            float time = empty ? Mathf.Max(ReloadTime, ReloadEmptyTime) : ReloadTime;
            return !hasOldMagazine || drop ? time * DropReloadFactor : time;
        }

        public const float DropReloadFactor = 0.7f;

        /// <summary>Schade-factor per lichaamsdeel: hoofd, borst (1), buik, armen, benen.</summary>
        public float ZoneMultiplier(HitZone zone)
        {
            switch (zone)
            {
                case HitZone.Head: return HeadMultiplier;
                case HitZone.Stomach: return StomachMultiplier;
                case HitZone.Arm: return ArmMultiplier;
                case HitZone.Limb: return LimbMultiplier;
                default: return 1f;
            }
        }

        /// <summary>Kogels één voor één (M24): grendel open/dicht plus een vaste tijd per kogel.</summary>
        public float SingleRoundsDuration(int rounds)
        {
            return ReloadTime * (0.38f + 0.62f * Mathf.Clamp(rounds, 1, MagazineSize) / Mathf.Max(1, MagazineSize));
        }

        /// <summary>Waar in de reload (0..1) de kogels erin gaan: van SingleRoundsStart tot SingleRoundsEnd.</summary>
        public const float SingleRoundsStart = 0.22f;
        public const float SingleRoundsEnd = 0.84f;

        /// <summary>Hoeveel kogels er na een reload maximaal in zitten (30+1 met een kogel in de kamer).</summary>
        public int MaxLoaded(int roundsInMagazine)
        {
            return MagazineSize + (ChamberRound && roundsInMagazine > 0 ? 1 : 0);
        }

        public static string AmmoName(AmmoType type)
        {
            switch (type)
            {
                case AmmoType.Rifle762: return "7.62 munitie";
                case AmmoType.Pistol9mm: return "9mm munitie";
                case AmmoType.Sniper308: return ".308 munitie";
                default: return "munitie";
            }
        }
    }
}
