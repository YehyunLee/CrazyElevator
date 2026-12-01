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
    // A Bouncer aboard keeps everyone calm. Tutorial practice is exempt.
    public sealed partial class ElevatorManager
    {
        const float AngryRattle = 2f, FuriousRattle = 3f;
        const float RattleCoolSeconds = 8f;

        readonly Dictionary<Rider, float> riderRattle = new Dictionary<Rider, float>();
        readonly HashSet<Rider> furiousRiders = new HashSet<Rider>();
        readonly List<Rider> rattleScratch = new List<Rider>();
        bool emergencyStopPending;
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
            if (HasBouncer)
            {
                ShowActionFeedback("BOUNCER: \"I GOT YOU, FOLKS!\"", true);
                return;
            }
            int rattled = 0;
            bool angry = false, furious = false;
            foreach (Rider rider in round.Riders)
            {
                if (!round.Owns(rider) || exiting.ContainsKey(rider) || furiousRiders.Contains(rider)) continue;
                riderRattle.TryGetValue(rider, out float level);
                level = Mathf.Floor(level) + 1f;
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
            if (furious)
            {
                emergencyStopPending = true;
                ShowActionFeedback("RAGE QUIT! EMERGENCY STOP", false, true);
                notice = "A passenger had enough bumping and pulled the emergency stop!";
                Play(NextAuthoredClip(angryDeliverySfx01, angryDeliverySfx02, ref angryDeliverySfxIndex, buzz), .95f);
            }
            else if (angry)
            {
                ShowActionFeedback("PASSENGERS ANGRY · HALF PAY", false, true);
                Play(NextAuthoredClip(angryDeliverySfx01, angryDeliverySfx02, ref angryDeliverySfxIndex, buzz), .7f);
            }
            else ShowActionFeedback("HEY! WATCH IT!", false);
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
                    float level = riderRattle[rider] - dt / RattleCoolSeconds;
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
        internal void DrawRattleBadge(Camera camera, Rect view, float scale)
        {
            if (Event.current.type != EventType.Repaint || camera == null || exteriorCar == null) return;
            float level = CabinRattle;
            if (level < .35f) return;
            Vector3 projected = camera.WorldToScreenPoint(CarTopWorld() + Vector3.up * 2.4f);
            if (projected.z <= 0f) return;
            Vector2 centre = new Vector2(projected.x, Screen.height - projected.y);
            if (!view.Contains(centre)) return;
            centre.x += Mathf.Sin(Time.unscaledTime * 55f) * 6f * scale * rattleShake;
            bool furious = level >= FuriousRattle;
            int pips = Mathf.Clamp(Mathf.CeilToInt(level - .001f), 1, 3);
            Color accent = furious ? MenuPresentation.Coral : level >= AngryRattle - .001f
                ? new Color32(255, 150, 60, 255) : MenuPresentation.Brass;

            float pulse = 1f + .12f * rattleShake + (furious ? .06f * Mathf.Sin(Time.unscaledTime * 12f) : 0f);
            Vector2 size = new Vector2(96f, 34f) * scale * pulse;
            Rect plate = new Rect(centre - size * .5f, size);
            MenuPresentation.Paint(new Rect(plate.x, plate.y + 3f * scale, plate.width, plate.height), MenuPresentation.Ink);
            MenuPresentation.Paint(plate, accent);
            rattleFaceTexture ??= PassengerIconLibrary.CreateAngryFace(MenuPresentation.Paper, MenuPresentation.Ink);
            float face = plate.height - 6f * scale;
            GUI.DrawTexture(new Rect(plate.x + 4f * scale, plate.y + 3f * scale, face, face), rattleFaceTexture);
            for (int i = 0; i < 3; i++)
            {
                float pip = 11f * scale;
                Rect dot = new Rect(plate.x + face + 12f * scale + i * (pip + 5f * scale),
                    plate.center.y - pip * .5f, pip, pip);
                MenuPresentation.Paint(dot, i < pips ? MenuPresentation.Ink : new Color(0f, 0f, 0f, .2f));
            }
        }

        void ReleaseRattle()
        {
            if (rattleFaceTexture != null) Destroy(rattleFaceTexture);
        }
    }
}
