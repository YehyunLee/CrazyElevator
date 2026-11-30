using UnityEngine;
using CrazyElevator.Shared;

namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;

    // Passenger tricks aimed at the other elevator in 1v1. Each trick fires on a
    // happy (on-time) delivery and each has a counter passenger in the same world:
    //   Inky (OCTOPUS, underwater)  inks the rival: slowed for a few seconds.   Diver blocks it.
    //   Pip (THIEF, forest)         pickpockets points from the rival.          Mushroom blocks it.
    //   Cosmo (COMET, space)        drops a star on the rival: dizzy and stunned. Astronaut blocks it.
    // Existing passengers that gained 1v1 roles:
    //   Courier: an on-time delivery gives an Express speed boost.
    //   Astronaut: collisions cannot knock the car back while aboard (counters the Bouncer).
    // With no rival (solo practice) a trick pays a small bonus instead.
    public sealed partial class ElevatorManager
    {
        const float InkSeconds = 4f;
        const float InkSpeed = .6f;
        const float StarStunSeconds = 1.6f;
        const float StarStunSpeed = .25f;
        const float ExpressSeconds = 3f;
        const float ExpressSpeed = 1.3f;
        const int PickpocketPoints = 60;
        const int SoloTrickBonus = 25;

        float inkedTime, starStunTime, expressBoostTime, inkPuffClock;

        // Folded into WorldHazardSpeedMultiplier, so it scales cruise, limit and acceleration.
        float RivalrySpeedMultiplier => (inkedTime > 0f ? InkSpeed : 1f)
            * (starStunTime > 0f ? StarStunSpeed : 1f)
            * (expressBoostTime > 0f ? ExpressSpeed : 1f);

        internal bool IsInked => inkedTime > 0f;

        void TickRivalry(float dt)
        {
            inkedTime = Mathf.Max(0f, inkedTime - dt);
            starStunTime = Mathf.Max(0f, starStunTime - dt);
            expressBoostTime = Mathf.Max(0f, expressBoostTime - dt);
            if (dt <= 0f) return;
            // An inked car trails a dark cloud so both players can see who got hit.
            if (inkedTime > 0f)
            {
                inkPuffClock -= dt;
                if (inkPuffClock <= 0f)
                {
                    inkPuffClock = .16f;
                    EmitPuffBurst(ShaftWorldPosition + Vector3.up * Random.Range(.5f, 2.5f), 2,
                        new Color32(58, 36, 92, 255), 1.6f);
                }
            }
            // Express boost leaves a short trail of sparkles.
            if (expressBoostTime > 0f && MovingInShaft)
            {
                inkPuffClock -= dt;
                if (inkPuffClock <= 0f)
                {
                    inkPuffClock = .12f;
                    EmitSparkles(CarFeetWorld() + Vector3.up * .6f, 1, new Color32(255, 186, 74, 255));
                }
            }
        }

        void ResetRivalry()
        {
            inkedTime = starStunTime = expressBoostTime = inkPuffClock = 0f;
        }

        // Art to show for a trickster until its own prefab has been built.
        internal static string RivalArtFallback(string kind) => kind switch
        {
            "OCTOPUS" => "HANDYMAN",
            "THIEF" => "GOBLIN",
            "COMET" => "ASTRONAUT",
            _ => kind
        };

        bool RivalTricksAllowed => !MenuManager.TutorialActive && round != null && !round.Finished;

        ElevatorManager TrickTarget()
        {
            if (Match == null || !Match.HasCompetitiveOpponent) return null;
            ElevatorManager other = MatchOpponent;
            return other != null && other.round != null && !other.round.Finished ? other : null;
        }

        // Called after every delivery reaction.
        void ApplyRivalryDelivery(Rider rider, OffboardResult result, int points)
        {
            if (rider == null || result != OffboardResult.Happy || points <= 0 || !RivalTricksAllowed) return;
            if (rider.Kind == "COURIER") GrantExpressBoost();
            if (rider.HasFeature(PassengerFeature.InkSplat)) InkTheRival();
            if (rider.HasFeature(PassengerFeature.Pickpocket)) PickpocketTheRival();
            if (rider.HasFeature(PassengerFeature.StarStrike)) StarStrikeTheRival();
        }

        void GrantExpressBoost()
        {
            expressBoostTime = ExpressSeconds;
            ShowActionFeedback("EXPRESS BOOST!", true);
            AddCarSquashImpulse(new Vector2(-1.2f, 2f));
            if (!IsNpc) SfxManager.Instance?.PlayBoostWhoosh(.55f);
        }

        void PaySoloTrickBonus(string label)
        {
            AwardBumpPoints(SoloTrickBonus, CarTopWorld());
            ShowActionFeedback(label + " +" + SoloTrickBonus, true);
        }

        void TrickBlocked(ElevatorManager target, string targetLabel, string label, Color colour)
        {
            target.ShowActionFeedback(targetLabel, true, true);
            target.EmitSparkles(target.CarTopWorld(), 10, colour);
            target.AddCarSquashImpulse(new Vector2(1.2f, -1f));
            ShowActionFeedback(label, false);
            if (!target.IsNpc) SfxManager.Instance?.PlayPop(.6f);
        }

        // ---------- Inky: ink splat ----------
        void InkTheRival()
        {
            ElevatorManager target = TrickTarget();
            if (target == null) { PaySoloTrickBonus("INK TIP"); return; }
            if (target.round.HasOnboardFeature(PassengerFeature.BlocksTornado))
            {
                TrickBlocked(target, "DIVER MASK BLOCKED THE INK!", "INK BLOCKED BY DIVER", new Color32(120, 210, 255, 255));
                return;
            }
            ShowActionFeedback("SPLAT! RIVAL INKED", true, true);
            target.ReceiveInk();
        }

        internal void ReceiveInk()
        {
            inkedTime = InkSeconds;
            travelVelocity *= InkSpeed;
            railVelocity *= InkSpeed;
            boostAxis = 0f; boostHeld = false;
            collisionImpact = Mathf.Max(collisionImpact, .7f);
            ShowActionFeedback("INKED! SLOWED", false, true);
            notice = "INKED! Your elevator is slowed for a few seconds.";
            EmitPuffBurst(CarTopWorld(), 16, new Color32(70, 40, 110, 255), 5.5f);
            EmitPuffBurst(ShaftWorldPosition + Vector3.up * 1.2f, 10, new Color32(36, 24, 58, 255), 3.5f);
            AddCarSquashImpulse(new Vector2(2.4f, -2.2f));
            PunchShaftZoom(.6f);
            SfxManager.Instance?.PlaySplat(IsNpc ? .45f : .8f);
        }

        // ---------- Pip: pickpocket ----------
        void PickpocketTheRival()
        {
            ElevatorManager target = TrickTarget();
            if (target == null) { PaySoloTrickBonus("FOUND COINS"); return; }
            if (target.round.HasOnboardFeature(PassengerFeature.ForestSporeGuard))
            {
                TrickBlocked(target, "SPORES SCARED THE THIEF!", "PICKPOCKET FAILED", new Color32(255, 150, 140, 255));
                return;
            }
            int stolen = Mathf.Min(PickpocketPoints, Mathf.Max(0, target.round.Score));
            if (stolen <= 0)
            {
                ShowActionFeedback("RIVAL'S POCKETS ARE EMPTY", false);
                return;
            }
            target.round.Score -= stolen;
            target.ShowScorePenalty("PICKPOCKETED! -" + stolen, stolen);
            target.EmitSparkles(target.CarTopWorld(), 12, new Color32(255, 210, 70, 255));
            target.AddCarSquashImpulse(new Vector2(-1.4f, 1.8f));
            // The coins visibly fly from the rival's car into this player's score.
            AwardBumpPoints(stolen, target.CarTopWorld());
            ShowActionFeedback("STOLE " + stolen + " POINTS!", true, true);
            if (!IsNpc || !target.IsNpc) SfxManager.Instance?.PlayComboCoin(6, .7f);
        }

        // ---------- Cosmo: star strike ----------
        void StarStrikeTheRival()
        {
            ElevatorManager target = TrickTarget();
            if (target == null) { PaySoloTrickBonus("STAR BONUS"); return; }
            if (target.round.HasOnboardFeature(PassengerFeature.GravityAnchor))
            {
                TrickBlocked(target, "TETHER HELD! STAR BOUNCED OFF", "STAR BLOCKED BY TETHER", new Color32(150, 200, 255, 255));
                return;
            }
            ShowActionFeedback("STAR STRIKE!", true, true);
            target.ReceiveStarStrike();
        }

        internal void ReceiveStarStrike()
        {
            starStunTime = StarStunSeconds;
            travelVelocity *= .2f;
            railVelocity *= .2f;
            boostAxis = 0f; boostHeld = false;
            carSpin = 1f;
            collisionImpact = 1f;
            ShowActionFeedback("BONK! SEEING STARS", false, true);
            notice = "A falling star stunned your elevator!";
            EmitStarFall(CarTopWorld());
            EmitConfetti(CarTopWorld(), 18, .7f);
            AddCarSquashImpulse(new Vector2(3f, -3.2f));
            PunchShaftZoom(.9f);
            SfxManager.Instance?.PlayStarBonk(IsNpc ? .5f : .85f);
        }

        // Golden sparks rain onto the car from above.
        void EmitStarFall(Vector3 impact)
        {
            if (!JuiceVisible) return;
            EnsureJuiceParticles();
            if (puffParticles == null) return;
            int count = JuiceCount(18);
            for (int i = 0; i < count; i++)
            {
                float height = Random.Range(6f, 12f);
                var star = new ParticleSystem.EmitParams
                {
                    position = impact + new Vector3(Random.Range(-2.4f, 2.4f), height, -1.8f),
                    velocity = new Vector3(Random.Range(-1f, 1f), -height / .4f, 0f),
                    startLifetime = .42f,
                    startSize = Random.Range(.45f, .9f),
                    startColor = Color.Lerp(new Color32(255, 236, 120, 255), new Color32(255, 160, 60, 255), Random.value)
                };
                puffParticles.Emit(star, 1);
            }
        }

        // ---------- Astronaut: anchored against knockback ----------
        bool AnchoredAgainstKnockback => !MenuManager.TutorialActive && round != null
            && round.HasOnboardFeature(PassengerFeature.GravityAnchor);

        // Returns true when the tether absorbed the knockback.
        bool TryAnchorKnockback(float slowSeconds)
        {
            if (!AnchoredAgainstKnockback) return false;
            ApplyMatchCollision(slowSeconds * .5f, .55f);
            ShowActionFeedback("TETHERED! NO KNOCKBACK", true);
            notice = "The Astronaut's tether held the car in place.";
            EmitSparkles(CarTopWorld(), 6, new Color32(150, 200, 255, 255));
            return true;
        }
    }
}
