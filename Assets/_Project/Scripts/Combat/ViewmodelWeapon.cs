using System;
using Sweep.Player;
using UnityEngine;

namespace Sweep.Combat
{
    public sealed class ViewmodelWeapon : MonoBehaviour
    {
        [SerializeField] private WeaponDefinition[] definitions;
        [SerializeField] private WeaponVisual[] visuals;
        [SerializeField] private ViewmodelArms arms;
        [SerializeField] private float kickRecovery = 14f;

        private WeaponDefinition current;
        private WeaponVisual currentVisual;
        private float kickBack;
        private float kickPitch;
        private float reloadStart;
        private float reloadDuration;
        private bool reloadEmpty;
        private int reloadRounds;
        private int reloadCue;
        private bool initialized;
        private bool wasPreview;
        private float equipStart = -10f;
        private const float EquipTime = 0.4f;

        public WeaponVisual CurrentVisual => currentVisual;

        /// <summary>Wordt aangeroepen voor geluiden tijdens de reload (clip, volume).</summary>
        public Action<AudioClip, float> PlaySound;

        public void SetWeapon(WeaponDefinition weapon)
        {
            if (initialized && weapon == current)
            {
                return;
            }

            initialized = true;
            current = weapon;
            currentVisual = null;
            for (int i = 0; i < visuals.Length; i++)
            {
                bool active = weapon != null && definitions[i] == weapon;
                visuals[i].gameObject.SetActive(active);
                if (active)
                {
                    currentVisual = visuals[i];
                }
            }

            if (arms != null)
            {
                arms.gameObject.SetActive(currentVisual != null);
                if (currentVisual != null)
                {
                    arms.SetTargets(currentVisual.GripRight, currentVisual.GripLeft, weapon);
                }
            }

            kickBack = 0f;
            kickPitch = 0f;
            equipStart = Time.time;
            CancelReload();
        }

        public void Kick(WeaponDefinition weapon)
        {
            kickBack += weapon.RecoilKick;
            // Begrensd: anders klapt een zwaar wapen (sniper) als een plank omhoog in beeld.
            kickPitch += Mathf.Min(weapon.RecoilPitch * 2.5f, 4.5f);
            if (currentVisual != null)
            {
                currentVisual.Flash();
            }
        }

        public void StartReload(float duration)
        {
            StartReload(duration, false, 0);
        }

        /// <summary>Start de reload-animatie. empty = lege reload (met grendel), rounds = aantal kogels (M24).</summary>
        public void StartReload(float duration, bool empty, int rounds)
        {
            reloadStart = Time.time;
            reloadDuration = duration;
            reloadEmpty = empty;
            reloadRounds = Mathf.Clamp(rounds, 1, 5);
            reloadCue = 0;
        }

        /// <summary>Reload afgebroken: alles terug op zijn plek.</summary>
        public void CancelReload()
        {
            reloadDuration = 0f;
            reloadCue = 0;
            if (currentVisual != null)
            {
                currentVisual.ResetMovingParts();
            }

            if (arms != null)
            {
                arms.SetLeftReach(Vector3.zero, 0f);
            }
        }

        public void Tick(float aimBlend, bool reloading, float deltaTime)
        {
            if (current == null || currentVisual == null)
            {
                return;
            }

            if (ViewmodelTuning.ForceAim >= 0f)
            {
                aimBlend = ViewmodelTuning.ForceAim;
            }

            float recovery = 1f - Mathf.Exp(-kickRecovery * deltaTime);
            kickBack = Mathf.Lerp(kickBack, 0f, recovery);
            kickPitch = Mathf.Lerp(kickPitch, 0f, recovery);

            Vector3 aimPosition = new Vector3(0f, 0f, current.AimDistance);
            if (currentVisual.Sight != null)
            {
                aimPosition -= currentVisual.Sight.localPosition;
            }

            aimPosition += current.AimOffset;

            float aim = Mathf.SmoothStep(0f, 1f, aimBlend);
            Vector3 position = Vector3.Lerp(current.HipPosition, aimPosition, aim);
            // Wisselen: het wapen komt van onder uit beeld omhoog.
            float equip = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.time - equipStart) / EquipTime));
            Vector3 equipOffset = new Vector3(0.02f, -0.28f, -0.05f) * equip;
            float equipPitch = 35f * equip;
            Vector3 reloadOffset = Vector3.zero;
            float reloadPitch = 0f;
            float reloadRoll = 0f;
            float reloadYaw = 0f;

            bool previewReload = ViewmodelTuning.ForcePhase >= 0f && !reloading;
            if (previewReload)
            {
                // Dev: reload-houding vastzetten op een fase (vm phase 0..1), zonder echt te herladen.
                reloadEmpty = ViewmodelTuning.PreviewEmpty;
                reloadRounds = 3;
            }

            if ((reloading && reloadDuration > 0f) || previewReload)
            {
                float phase = previewReload ? ViewmodelTuning.ForcePhase : Mathf.Clamp01((Time.time - reloadStart) / reloadDuration);
                // Wapen kantelen zodat je het magazijn en de linkerhand ziet: snel in, vasthouden, terug.
                float dip = Seg(phase, 0f, 0.14f) * (1f - Seg(phase, 0.88f, 1f));
                reloadOffset = current.ReloadPoseOffset * dip;
                position += reloadOffset;
                reloadPitch = current.ReloadPoseRotation.x * dip;
                reloadYaw = current.ReloadPoseRotation.y * dip;
                reloadRoll = current.ReloadPoseRotation.z * dip;
                AnimateReload(phase);
            }
            else if (reloadDuration > 0f || wasPreview)
            {
                CancelReload();
            }

            wasPreview = previewReload;

            transform.localPosition = position + new Vector3(0f, 0f, -kickBack);
            transform.localRotation = Quaternion.Euler(-kickPitch + reloadPitch, reloadYaw, reloadRoll);
            if (current.HoldPose != null && arms != null)
            {
                Quaternion offsetRotation = Quaternion.Euler(Vector3.Lerp(current.PoseHipRotation, Vector3.zero, aim)) * Quaternion.Euler(-kickPitch, 0f, 0f);
                arms.SetWeaponTwist(Quaternion.Euler(reloadPitch, reloadYaw, reloadRoll));
                arms.SetPoseOffsets(current.AimOffset * aim + current.PoseHipOffset * (1f - aim) + reloadOffset + equipOffset + new Vector3(0f, 0f, -kickBack), offsetRotation * Quaternion.Euler(equipPitch, 0f, 0f));
            }

            bool hide = current.Scoped && aimBlend > 0.9f && !reloading;
            if (currentVisual.gameObject.activeSelf == hide)
            {
                currentVisual.gameObject.SetActive(!hide);
                if (arms != null)
                {
                    arms.gameObject.SetActive(!hide);
                }
            }
        }

        // ---------------------------------------------------------------- reload

        private static float Seg(float t, float a, float b)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
        }

        private void Cue(int index, AudioClip clip, float volume)
        {
            if (reloadCue >= index)
            {
                return;
            }

            reloadCue = index;
            if (clip != null && PlaySound != null)
            {
                PlaySound(clip, volume);
            }
        }

        /// <summary>
        /// Procedurele reload: het magazijn gaat er echt uit en erin, de linkerhand volgt het magazijn
        /// en bij een lege reload trekt hij aan de grendel. Alles in de ruimte van het wapen
        /// (X rechts, Y omhoog, Z vooruit).
        /// </summary>
        private void AnimateReload(float phase)
        {
            WeaponVisual visual = currentVisual;
            Vector3 grip = visual.GripLeft != null ? visual.GripLeft.localPosition : Vector3.zero;
            Vector3 reach = grip;
            float weight = 0f;

            if (current.Reload == ReloadStyle.SingleRounds)
            {
                AnimateSingleRounds(visual, phase, ref reach, ref weight);
            }
            else
            {
                float magEnd = reloadEmpty && visual.Bolt != null ? 0.72f : 1f;
                float m = Mathf.Clamp01(phase / magEnd);
                AnimateMagazine(visual, m, ref reach, ref weight);
                if (magEnd < 1f && phase > magEnd)
                {
                    AnimateBoltPull(visual, (phase - magEnd) / (1f - magEnd), ref reach, ref weight);
                }
            }

            if (arms != null)
            {
                arms.SetLeftReach(reach, weight);
            }
        }

        private void AnimateMagazine(WeaponVisual visual, float m, ref Vector3 reach, ref float weight)
        {
            if (visual.Magazine == null)
            {
                return;
            }

            Vector3 magRest = visual.MagazineRest;
            // Uit: omlaag en iets naar voren gekanteld. Erin: van onder terug omhoog.
            float outAmount = Seg(m, 0.12f, 0.45f);
            float inAmount = Seg(m, 0.5f, 0.82f);
            float depth = 0.2f * outAmount * (1f - inAmount);
            float tilt = 25f * outAmount * (1f - inAmount);
            Vector3 offset = new Vector3(0f, -depth, depth * 0.25f);
            visual.PoseMagazine(offset, Quaternion.Euler(tilt, 0f, 0f));

            // Hand: naar het magazijn, ermee mee naar beneden, nieuw magazijn omhoog, terug naar de handguard.
            float toMag = Seg(m, 0f, 0.12f);
            float back = Seg(m, 0.84f, 1f);
            weight = 0.85f * toMag * (1f - back);
            reach = magRest + offset * 0.35f + new Vector3(-0.01f, -0.02f, 0.02f);

            if (m > 0.14f)
            {
                Cue(1, current.MagOutSound != null ? current.MagOutSound : current.DrySound, 0.8f);
            }

            if (m > 0.8f)
            {
                Cue(2, current.MagInSound != null ? current.MagInSound : current.DrySound, 0.9f);
            }
        }

        private void AnimateBoltPull(WeaponVisual visual, float q, ref Vector3 reach, ref float weight)
        {
            Vector3 boltRest = visual.BoltRest;
            float pull = Seg(q, 0.3f, 0.55f) * (1f - Seg(q, 0.58f, 0.66f));
            visual.PoseBolt(new Vector3(0f, 0f, -0.07f * pull), Quaternion.identity);
            float toBolt = Seg(q, 0f, 0.3f);
            float back = Seg(q, 0.68f, 1f);
            weight = Mathf.Max(weight, toBolt * (1f - back));
            reach = Vector3.Lerp(reach, boltRest + new Vector3(0f, 0f, -0.07f * pull), toBolt * (1f - back));
            if (q > 0.58f)
            {
                Cue(3, current.BoltPullSound != null ? current.BoltPullSound : current.CycleSound, 0.9f);
            }
        }

        private void AnimateSingleRounds(WeaponVisual visual, float phase, ref Vector3 reach, ref float weight)
        {
            Vector3 boltRest = visual.Bolt != null ? visual.BoltRest : reach;
            Vector3 well = visual.MagWell != null ? visual.MagWell.localPosition : boltRest;

            // Grendel open (omhoog draaien + naar achter), kogels erin, grendel dicht.
            float open = Seg(phase, 0.06f, 0.2f) * (1f - Seg(phase, 0.84f, 0.95f));
            visual.PoseBolt(new Vector3(0f, 0f, -0.08f * open), Quaternion.Euler(0f, 0f, 65f * Mathf.Min(1f, open * 2f)));

            float toBolt = Seg(phase, 0f, 0.08f);
            float back = Seg(phase, 0.95f, 1f);
            weight = toBolt * (1f - back);
            Vector3 boltHand = boltRest + new Vector3(0f, 0f, -0.08f * open);

            reach = boltHand;
            if (phase > 0.22f && phase < 0.84f)
            {
                // Elke kogel: hand omlaag (pakken), naar de opening, duwen.
                float t = (phase - 0.22f) / 0.62f * reloadRounds;
                float cycle = t - Mathf.Floor(t);
                float down = Mathf.Sin(cycle * Mathf.PI);
                reach = Vector3.Lerp(well, well + new Vector3(-0.03f, -0.1f, 0.02f), down);
                int round = Mathf.Min(reloadRounds, Mathf.FloorToInt(t)) + 1;
                if (cycle > 0.85f)
                {
                    Cue(3 + round, current.RoundInSound != null ? current.RoundInSound : current.DrySound, 0.7f);
                }
            }

            if (phase > 0.9f)
            {
                Cue(20, current.CycleSound, 0.9f);
            }
        }
    }
}
