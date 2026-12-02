using System.Collections.Generic;
using UnityEngine;
using CrazyElevator.Shared;

namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;

    // Passengers hate being bumped around. Every elevator collision rattles each
    // rider aboard both cars:
    //   1 bump  - "HEY!" (no cost yet)
    //   2 bumps - angry: half points on delivery (Mood 1)
    //   3 bumps - had enough: they pull the emergency stop, the car docks at the
    //             nearest floor and they storm out (wrong-stop penalty).
    // Anger cools off by one level every RattleCoolSeconds without a bump.
    // A Mushroom aboard keeps everyone calm (soothing spores). Tutorial practice is exempt.
    public sealed partial class ElevatorManager
    {
        const float AngryRattle = 2f, FuriousRattle = 3f;
        const float RattleCoolSeconds = 8f;

        readonly Dictionary<Rider, float> riderRattle = new Dictionary<Rider, float>();
        readonly HashSet<Rider> furiousRiders = new HashSet<Rider>();
        readonly List<Rider> rattleScratch = new List<Rider>();
        bool emergencyStopPending;
        // Anger holds for a few seconds after a bump before it starts to cool.
        const float RattleHoldSeconds = 4f;
        float lastRattleTime = -100f;
        static bool rattleTipShown;
        float rattleShake;
        Texture2D rattleFaceTexture;

        internal bool HasFuriousRider(Rider rider) => rider != null && furiousRiders.Contains(rider);

        // Highest anger among riders aboard (0..3), for the badge over the car.
        float CabinRattle
        {
            get
            {
                float highest = 0f;
                foreach (var pair in riderRattle)
                    if (round != null && round.Owns(pair.Key)) highest = Mathf.Max(highest, pair.Value);
                return highest;
            }
        }

        internal void RattlePassengers()
        {
            if (MenuManager.TutorialActive || round == null || round.Finished) return;
            if (round.HasOnboardFeature(PassengerFeature.ForestSporeGuard))
            {
                ShowActionFeedback("MUSHROOM SPORES KEEP RIDERS CALM", true);
                EmitPuffBurst(CarTopWorld(), 8, new Color32(255, 190, 200, 255), 2.5f);
                return;
            }
            int rattled = 0;
            bool angry = false, furious = false;
            foreach (Rider rider in round.Riders)
            {
                if (!round.Owns(rider) || exiting.ContainsKey(rider) || furiousRiders.Contains(rider)) continue;
                riderRattle.TryGetValue(rider, out float level);
                // Each bump climbs one whole level above the current (cooling) anger:
                // 1 = annoyed, 2 = angry, 3 = rage quit. Rounding down here used to
                // reset every bump to level 1 because anger cools a little each frame.
                level = level < .35f ? 1f : Mathf.Min(FuriousRattle, Mathf.Ceil(level - .01f) + 1f);
                riderRattle[rider] = level;
                rattled++;
                if (level >= FuriousRattle)
                {
                    furiousRiders.Add(rider);
                    rider.Mood = 0;
                    rider.Status = "That's it, I'm out!";
                    furious = true;
                }
                else if (level >= AngryRattle)
                {
                    rider.Mood = Mathf.Min(rider.Mood, 1);
                    rider.Status = "Stop bumping!";
                    angry = true;
                }
            }
            if (rattled == 0) return;
            rattleShake = 1f;
            lastRattleTime = Time.time;
            // Steam puffs out of the car and the riders grumble, louder each level.
            int mood = furious ? 3 : angry ? 2 : 1;
            EmitPuffBurst(CarTopWorld() + Vector3.up * .4f, 5 + mood * 4,
                mood >= 2 ? (Color)new Color32(255, 140, 110, 255) : new Color32(250, 250, 250, 255), 3f + mood);
            PunchShaftZoom(.2f + .2f * mood);
            SfxManager.Instance?.PlayGrumble(mood, IsNpc ? .45f : .8f);
            if (furious)
            {
                emergencyStopPending = true;
                ShowActionFeedback("RAGE QUIT! EMERGENCY STOP", false, true);
                notice = "A passenger had enough bumping and pulled the emergency stop!";
                Play(NextAuthoredClip(angryDeliverySfx01, angryDeliverySfx02, ref angryDeliverySfxIndex, buzz), .95f);
            }
            else if (angry)
            {
                ShowActionFeedback("RIDERS ANGRY: HALF PAY · ONE MORE BUMP = RAGE QUIT", false, true);
                Play(NextAuthoredClip(angryDeliverySfx01, angryDeliverySfx02, ref angryDeliverySfxIndex, buzz), .7f);
            }
            else if (!rattleTipShown)
            {
                // The first bump of the match explains the rule once.
                rattleTipShown = true;
                ShowActionFeedback("BUMPS ANNOY YOUR RIDERS · 3 BUMPS = THEY QUIT", false, true);
            }
            else ShowActionFeedback("HEY! RIDERS ANNOYED (1/3 BUMPS)", false);
        }

        void TickRattle(float dt)
        {
            rattleShake = Mathf.Max(0f, rattleShake - dt * 2.5f);
            if (riderRattle.Count > 0)
            {
                rattleScratch.Clear();
                rattleScratch.AddRange(riderRattle.Keys);
                foreach (Rider rider in rattleScratch)
                {
                    if (round == null || !round.Owns(rider))
                    {
                        riderRattle.Remove(rider);
                        furiousRiders.Remove(rider);
                        continue;
                    }
                    if (furiousRiders.Contains(rider)) continue;
                    float level = Time.time - lastRattleTime < RattleHoldSeconds
                        ? riderRattle[rider] : riderRattle[rider] - dt / RattleCoolSeconds;
                    if (level <= 0f) riderRattle.Remove(rider);
                    else riderRattle[rider] = level;
                }
            }
            // The stop waits until the collision recoil has played out.
            if (emergencyStopPending && phase == Phase.Moving && !(strongCollisionRecoil && collisionRecoilTimer > 0f))
            {
                emergencyStopPending = false;
                RequestFloorStop();
            }
            if (phase != Phase.Moving) emergencyStopPending = false;
        }

        void ResetRattle()
        {
            riderRattle.Clear();
            furiousRiders.Clear();
            emergencyStopPending = false;
            rattleShake = 0f;
        }

        // Angry face and anger pips over the car in the shaft view.
        internal void DrawRattleBadge(Camera camera, Rect view, float scale, float raise = 0f)
        {
            if (Event.current.type != EventType.Repaint || camera == null || exteriorCar == null) return;
            float level = CabinRattle;
            if (level < .35f) return;
            Vector3 projected = camera.WorldToScreenPoint(CarTopWorld() + Vector3.up * 2.4f);
            if (projected.z <= 0f) return;
            Vector2 centre = new Vector2(projected.x, Screen.height - projected.y - raise);
            if (!view.Contains(centre)) return;
            centre.x += Mathf.Sin(CrazyElevator.Trailer.TrailerTime.UnscaledTime * 55f) * 6f * scale * rattleShake;
            bool furious = level >= FuriousRattle;
            bool angry = level >= AngryRattle - .001f;
            int pips = Mathf.Clamp(Mathf.CeilToInt(level - .001f), 1, 3);
            Color accent = furious ? MenuPresentation.Coral : angry
                ? new Color32(255, 150, 60, 255) : MenuPresentation.Brass;
            // Plain words: how upset the riders are and how many bumps are left.
            string text = furious ? "RAGE QUIT!" : angry ? "RIDERS ANGRY · HALF PAY" : "RIDERS ANNOYED";

            // Riders' mood, shaking after each bump: face, words, and 3 bump pips.
            float pulse = 1f + .14f * rattleShake + (furious ? .07f * Mathf.Sin(CrazyElevator.Trailer.TrailerTime.UnscaledTime * 12f) : 0f);
            var measure = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(1, Mathf.RoundToInt(15f * scale)) };
            GameTypography.Apply(measure, true);
            float textWidth = measure.CalcSize(new GUIContent(text)).x / Mathf.Max(.01f, scale);
            Vector2 size = new Vector2(Mathf.Max(176f, textWidth + 66f), 44f) * scale * pulse;
            Rect plate = new Rect(centre - size * .5f, size);
            MenuPresentation.Card(plate, accent, furious, 4f * scale);
            rattleFaceTexture ??= PassengerIconLibrary.CreateAngryFace(MenuPresentation.Paper, MenuPresentation.Ink);
            float face = plate.height - 12f * scale;
            GUI.DrawTexture(new Rect(plate.x + 7f * scale, plate.y + 5f * scale, face, face), rattleFaceTexture);
            var label = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(1, Mathf.RoundToInt(15f * scale * pulse)),
                alignment = TextAnchor.MiddleLeft, wordWrap = false
            };
            GameTypography.Apply(label, true);
            MenuPresentation.Label(new Rect(plate.x + face + 13f * scale, plate.y + 3f * scale,
                plate.width - face - 20f * scale, plate.height * .55f), new GUIContent(text), label, MenuPresentation.Ink);
            for (int i = 0; i < 3; i++)
            {
                float pip = 8f * scale;
                Rect dot = new Rect(plate.x + face + 14f * scale + i * (pip + 4f * scale),
                    plate.yMax - pip - 9f * scale, pip, pip);
                MenuPresentation.Paint(dot, i < pips ? MenuPresentation.Ink : new Color(0f, 0f, 0f, .18f));
            }
        }

        // A rider storming out: angry red burst, steam, camera punch and a door slam.
        void JuiceRageQuit()
        {
            EmitPuffBurst(CarTopWorld(), 18, new Color32(235, 60, 50, 255), 6.5f);
            EmitPuffBurst(CarTopWorld() + Vector3.up, 10, new Color32(250, 250, 250, 255), 4f);
            AddCarSquashImpulse(new Vector2(3f, -3f));
            PunchShaftZoom(1f);
            collisionImpact = Mathf.Max(collisionImpact, 1f);
            SfxManager.Instance?.PlayRageQuit(IsNpc ? .5f : .9f);
        }

        void ReleaseRattle()
        {
            if (rattleFaceTexture != null) Destroy(rattleFaceTexture);
        }
    }
}
