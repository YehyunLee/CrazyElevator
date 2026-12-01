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
        float bubbledTime, bubbleGunClock = 3f, bubblePuffClock;
        const float BubbleSeconds = 1.6f;
        const float BubbleSpeed = .2f;
        const float BubbleGunCooldown = 6f;
        const float BubbleGunRange = 30f;
        const int LoveBonus = 40;
        const int FanClubBonusPerRider = 30;

        // Folded into WorldHazardSpeedMultiplier, so it scales cruise, limit and acceleration.
        float RivalrySpeedMultiplier => (inkedTime > 0f ? InkSpeed : 1f)
            * (starStunTime > 0f ? StarStunSpeed : 1f)
            * (bubbledTime > 0f ? BubbleSpeed : 1f)
            * (expressBoostTime > 0f ? ExpressSpeed : 1f);

        internal bool HasItemMagnet => round != null && round.HasOnboardFeature(PassengerFeature.ItemMagnet);

        internal bool IsInked => inkedTime > 0f;

        void TickRivalry(float dt)
        {
            inkedTime = Mathf.Max(0f, inkedTime - dt);
            starStunTime = Mathf.Max(0f, starStunTime - dt);
            expressBoostTime = Mathf.Max(0f, expressBoostTime - dt);
            bubbledTime = Mathf.Max(0f, bubbledTime - dt);
            if (dt <= 0f) return;
            TickBubbleGun(dt);
            // A bubbled car is wrapped in drifting bubbles.
            if (bubbledTime > 0f)
            {
                bubblePuffClock -= dt;
                if (bubblePuffClock <= 0f)
                {
                    bubblePuffClock = .1f;
                    float angle = Random.value * Mathf.PI * 2f;
                    Vector3 ring = new Vector3(Mathf.Cos(angle) * 3.2f, Mathf.Sin(angle) * 3.6f + 2f, 0f);
                    EmitSparkles(ShaftWorldPosition + ring, 1, new Color32(170, 230, 255, 255));
                }
            }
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
            bubbledTime = bubblePuffClock = 0f;
            bubbleGunClock = 3f;
        }

        // ---------- Bubbles: bubble gun ----------
        void TickBubbleGun(float dt)
        {
            if (!RivalTricksAllowed || round == null || !round.HasOnboardFeature(PassengerFeature.BubbleGun)) return;
            bubbleGunClock -= dt;
            if (bubbleGunClock > 0f) return;
            ElevatorManager target = TrickTarget();
            if (target == null || !target.MovingInShaft
                || (target.ShaftRoutePosition - ShaftRoutePosition).sqrMagnitude > BubbleGunRange * BubbleGunRange)
            {
                bubbleGunClock = .5f;  // Out of range: keep watching.
                return;
            }
            bubbleGunClock = BubbleGunCooldown;
            EmitBubbleShot(CarTopWorld(), target.CarTopWorld());
            ShowActionFeedback("BUBBLE GUN! PEW!", true);
            SfxManager.Instance?.PlayBubbleShot(IsNpc ? .45f : .75f);
            if (target.round.HasOnboardFeature(PassengerFeature.BlocksTornado))
            {
                TrickBlocked(target, "DIVER POPPED THE BUBBLE!", "BUBBLE POPPED BY DIVER", new Color32(120, 210, 255, 255));
                return;
            }
            target.ReceiveBubble();
        }

        internal void ReceiveBubble()
        {
            bubbledTime = BubbleSeconds;
            travelVelocity *= BubbleSpeed;
            railVelocity *= BubbleSpeed;
            boostAxis = 0f; boostHeld = false;
            ShowActionFeedback("BUBBLED! FLOATING...", false, true);
            EmitPuffBurst(CarTopWorld(), 14, new Color32(190, 236, 255, 255), 4f);
            AddCarSquashImpulse(new Vector2(1.6f, 1.6f));
        }

        // Bubbles stream from the shooter to the target car.
        void EmitBubbleShot(Vector3 from, Vector3 to)
        {
            if (!JuiceVisible) return;
            EnsureJuiceParticles();
            if (puffParticles == null) return;
            for (int i = 0; i < 10; i++)
            {
                float delay = i * .03f;
                var bubble = new ParticleSystem.EmitParams
                {
                    position = from + Random.insideUnitSphere * .4f,
                    velocity = (to - from) / (.4f + delay),
                    startLifetime = .4f + delay,
                    startSize = Random.Range(.5f, 1f),
                    startColor = new Color32(170, 230, 255, 255)
                };
                puffParticles.Emit(bubble, 1);
            }
        }

        // ---------- Coffee Intern: coffee break ----------
        // Called whenever a passenger boards this car.
        void ApplyBoardingAbility(Rider rider)
        {
            if (rider == null || round == null || !rider.HasFeature(PassengerFeature.CoffeeBreak)) return;
            int refreshed = 0;
            foreach (Rider other in round.Riders)
            {
                if (!round.Owns(other)) continue;
                other.Remaining = other.Patience;
                refreshed++;
            }
            ShowActionFeedback("COFFEE BREAK! PATIENCE REFILLED x" + refreshed, true, true);
            EmitPuffBurst(CarTopWorld() + Vector3.up, 10, new Color32(200, 150, 100, 255), 2.5f);
            EmitSparkles(CarTopWorld(), 8, new Color32(255, 240, 210, 255));
            if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayComboCoin(3, .45f);
        }

        // Art to show for a trickster until its own prefab has been built.
        internal static string RivalArtFallback(string kind) => kind switch
        {
            "OCTOPUS" => "HANDYMAN",
            "THIEF" => "GOBLIN",
            "COMET" => "ASTRONAUT",
            "COFFEE" => "INTERVIEW",
            "BUBBLER" => "HANDYMAN",
            "CUPID" => "FAIRY",
            "ROBOT" => "ASTRONAUT",
            "POPSTAR" => "ALIEN",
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
            if (rider.IsVip)
            {
                ShowActionFeedback("VIP DELIVERED! +250 BONUS", true, true);
                EmitConfetti(CarTopWorld(), 60, 1.2f);
                PunchShaftZoom(1f);
                if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayStartStinger();
            }
            // Cupid aboard: every other passenger delivered on time is a happy couple.
            if (round.HasOnboardFeature(PassengerFeature.LoveArrow) && !rider.HasFeature(PassengerFeature.LoveArrow))
            {
                AwardBumpPoints(LoveBonus, CarTopWorld());
                ShowActionFeedback("LOVE BONUS +" + LoveBonus, true);
                EmitSparkles(CarTopWorld(), 12, new Color32(255, 130, 190, 255));
            }
            // Popstar: the fans aboard pay for autographs.
            if (rider.HasFeature(PassengerFeature.FanClub))
            {
                int fans = 0;
                foreach (Rider other in round.Riders) if (round.Owns(other)) fans++;
                if (fans > 0)
                {
                    int bonus = fans * FanClubBonusPerRider;
                    AwardBumpPoints(bonus, CarTopWorld());
                    ShowActionFeedback("FAN CLUB! " + fans + " FANS +" + bonus, true, true);
                    EmitConfetti(CarTopWorld(), 30, 1f);
                }
            }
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
            if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayBoostWhoosh(.55f);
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
            if ((!target.IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayPop(.6f);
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
            if ((!IsNpc || !target.IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayComboCoin(6, .7f);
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

        internal void SparkleAt(Vector3 world, Color colour) => EmitSparkles(world, 1, colour);

        // ---------- Shaft items (ElevatorMatch.Items.cs) ----------
        internal Transform ShaftWorldRoot => exteriorCar != null ? exteriorCar.parent : null;

        internal Transform CreateShaftProp(string name, PrimitiveType kind, Vector3 local, Vector3 scale,
            Color colour, Transform parent, Vector3 euler = default)
            => Deco(name, kind, local, scale, colour, parent, euler);

        internal void CollectCoinItem(int points)
        {
            AwardBumpPoints(points, CarTopWorld());
            ShowActionFeedback("+" + points + " COINS!", true);
            EmitSparkles(CarTopWorld(), 12, new Color32(255, 214, 72, 255));
            AddCarSquashImpulse(new Vector2(-.8f, 1.2f));
            if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayComboCoin(4, .6f);
            NudgeJobSecurity(.1f);
        }

        internal void CollectTurboItem()
        {
            expressBoostTime = Mathf.Max(expressBoostTime, 4f);
            routeBoostPulse = 1f;
            ShowActionFeedback("TURBO!", true, true);
            EmitSparkles(CarFeetWorld() + Vector3.up, 10, new Color32(255, 150, 60, 255));
            AddCarSquashImpulse(new Vector2(-1.4f, 2.2f));
            PunchShaftZoom(.4f);
            if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayBoostWhoosh(.7f);
        }

        internal void HitOilItem()
        {
            if (round != null && round.HasOnboardFeature(PassengerFeature.GravityAnchor))
            {
                ShowActionFeedback("ANCHORED · NO SLIP", true);
                return;
            }
            inkedTime = Mathf.Max(inkedTime, 1.3f);
            carSpin = 1f;
            travelVelocity *= .5f;
            railVelocity *= .5f;
            ShowActionFeedback("OIL SLICK! SPIN OUT", false, true);
            EmitPuffBurst(CarFeetWorld() + Vector3.up * .5f, 10, new Color32(30, 26, 40, 255), 4f);
            AddCarSquashImpulse(new Vector2(2f, -1.8f));
            SfxManager.Instance?.PlaySplat(IsNpc ? .35f : .65f);
        }

        // ---------- Power chips ----------
        // Short "who's aboard and what they do" chips above the car, so every
        // passenger power is visible while it is active.
        static string PowerChipText(Rider rider)
        {
            switch (rider.Kind)
            {
                case "ELDERLY": return "GRANDMA · SLOW";
                case "PREGNANT": return "BABY · IMPATIENT";
                case "GROUP": return "TRIO · FAST + CANDY";
                case "HANDYMAN": return "HANDYMAN · NO RUST";
                case "HUNTER": return "HUNTER · STUNS";
                case "DIVER": return "DIVER · SHIELD";
                case "BOUNCER": return "BOUNCER · BIG BUMPS";
                case "BOSS": return "BOSS · BONUS";
                case "INTERVIEW": return "INTERVIEW · HURRY";
                case "COURIER": return "COURIER · EXPRESS";
                case "FAIRY": return "FAIRY · TIME FREEZE";
                case "GOBLIN": return "GOBLIN · RAIL DASH";
                case "MUSHROOM": return "MUSHROOM · CALM";
                case "ASTRONAUT": return "ASTRONAUT · ANCHOR";
                case "ALIEN": return "ALIEN · BEAM PICKUP";
                case "OCTOPUS": return "INKY · INK RIVAL";
                case "THIEF": return "PIP · PICKPOCKET";
                case "COMET": return "COSMO · STAR STRIKE";
                case "COFFEE": return "COFFEE · PATIENCE REFILL";
                case "BUBBLER": return "BUBBLES · BUBBLE GUN";
                case "CUPID": return "CUPID · +40 PER DROP";
                case "ROBOT": return "ROBO · ITEM MAGNET";
                case "POPSTAR": return "POPSTAR · FAN CLUB";
                default: return null;
            }
        }

        readonly System.Collections.Generic.List<string> powerChipKinds = new System.Collections.Generic.List<string>();

        // Returns the height (pixels) used, so the anger badge can sit above it.
        internal float DrawPowerChips(Camera camera, Rect view, float scale)
        {
            if (Event.current.type != EventType.Repaint || camera == null || exteriorCar == null || round == null) return 0f;
            powerChipKinds.Clear();
            Rider first = null, second = null, third = null;
            bool vipAboard = false;
            foreach (Rider rider in round.Riders)
            {
                if (round.Owns(rider) && rider.IsVip) vipAboard = true;
                if (!round.Owns(rider) || PowerChipText(rider) == null || powerChipKinds.Contains(rider.Kind)) continue;
                powerChipKinds.Add(rider.Kind);
                if (first == null) first = rider; else if (second == null) second = rider; else if (third == null) third = rider;
            }
            if (first == null && !vipAboard) return 0f;
            Vector3 projected = camera.WorldToScreenPoint(CarTopWorld() + Vector3.up * .8f);
            if (projected.z <= 0f) return 0f;
            Vector2 anchor = new Vector2(projected.x, Screen.height - projected.y);
            if (!view.Contains(anchor)) return 0f;
            var label = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(1, Mathf.RoundToInt(12f * scale)),
                alignment = TextAnchor.MiddleCenter, wordWrap = false
            };
            GameTypography.Apply(label, true);
            float chipHeight = 22f * scale, gap = 4f * scale, used = 0f;
            if (vipAboard)
            {
                // Carrying the VIP: a big pulsing gold chip.
                string vipText = "VIP ABOARD · +250 ON DROP";
                float pulse = 1f + .08f * Mathf.Sin(CrazyElevator.Trailer.TrailerTime.UnscaledTime * 6f);
                float vipWidth = (label.CalcSize(new GUIContent(vipText)).x + 26f * scale) * pulse;
                Rect vipChip = new Rect(anchor.x - vipWidth * .5f, anchor.y - chipHeight * 1.3f * pulse, vipWidth, chipHeight * 1.3f * pulse);
                MenuPresentation.Card(vipChip, new Color32(255, 205, 64, 255), true, 3f * scale);
                MenuPresentation.Label(vipChip, new GUIContent(vipText), label, MenuPresentation.Ink);
                used += vipChip.height + gap;
            }
            Rider[] chips = { first, second, third };
            for (int i = 0; i < chips.Length && chips[i] != null && first != null; i++)
            {
                string text = PowerChipText(chips[i]);
                float width = label.CalcSize(new GUIContent(text)).x + 18f * scale;
                Rect chip = new Rect(anchor.x - width * .5f, anchor.y - used - chipHeight, width, chipHeight);
                MenuPresentation.Card(chip, PassengerAbilityAccent(chips[i]), false, 2f * scale);
                MenuPresentation.Label(chip, new GUIContent(text), label, MenuPresentation.Ink);
                used += chipHeight + gap;
            }
            return used;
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
