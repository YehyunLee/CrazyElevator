using UnityEngine;
using UnityEngine.Rendering;
using CrazyElevator.Shared;
using ElevatorMatchType = CrazyElevator.Match.ElevatorMatch;

namespace CrazyElevator.Managers
{
    using Rider = CrazyElevator.Shared.Rider;
    // Game feel layer. Presentation only: scoring, movement and collisions stay
    // in their own files. This file owns
    //   - the action zoom of the shaft overview camera (frames the cars, not the whole building),
    //   - squash-and-stretch on the car (speed stretch, landing squash, hit wobble),
    //   - confetti, dust and sparkle bursts in the shaft view,
    //   - off-screen pickup / drop-off pointers for the shared camera.
    public sealed partial class ElevatorManager
    {
        [Header("Game feel")]
        [SerializeField, Tooltip("Zoom the shaft camera in on the cars instead of always framing every floor.")]
        bool shaftActionZoom = true;
        [SerializeField, Range(7f, 22f), Tooltip("Closest zoom: half the visible height in world units. Lower = closer.")]
        float shaftZoomMinHalfHeight = 10.5f;
        [SerializeField, Range(0f, 1.5f), Tooltip("Squash-and-stretch on the elevator car. 0 disables it.")]
        float carSquashStrength = 1f;
        [SerializeField, Range(0f, 2f), Tooltip("Confetti, dust and sparkle bursts in the shaft view.")]
        float juiceParticleAmount = 1f;

        // ---------- Action zoom ----------
        Vector2 shaftZoomCentre, shaftZoomCentreVelocity;
        float shaftZoomHalfHeight, shaftZoomHalfHeightVelocity, shaftZoomPunch;
        int shaftZoomFrame = -10;

        // ---------- Car squash ----------
        Vector3 exteriorCarHomeScale = Vector3.one;
        bool exteriorCarHomeScaleKnown;
        Vector2 carSquash, carSquashVelocity;
        Phase juicePreviousPhase = Phase.Intro;
        bool juicePreviousBoost;

        // ---------- Particles ----------
        ParticleSystem confettiParticles, puffParticles;
        Material confettiMaterial, puffMaterial;
        Texture2D puffTexture;

        static readonly Color[] ConfettiColours =
        {
            new Color32(255, 124, 104, 255), new Color32(75, 226, 202, 255), new Color32(255, 205, 82, 255),
            new Color32(255, 160, 214, 255), new Color32(140, 170, 255, 255), new Color32(176, 240, 122, 255)
        };

        bool ShaftActionZoomLive
        {
            get
            {
                if (!shaftActionZoom || round == null || round.Finished) return false;
                if (phase == Phase.Intro || phase == Phase.Countdown || phase == Phase.Results) return false;
                if (dimensionRevealActive) return false;
                if (Match == null) return true;
                if (Match.DimensionRevealActive || Match.Finished) return false;
                ElevatorManager other = MatchOpponent;
                return other == null || !other.IntroPlaying && !other.CountdownPlaying && !other.ShiftFinished;
            }
        }

        ElevatorManager MatchOpponent => Match == null ? null
            : Match.player == this ? Match.Rival : Match.player;

        // The camera that currently draws this car: the shared one belongs to seat 0.
        ElevatorManager ShaftCameraOwner => Match != null && Match.SharedShaftView && Match.player != null
            ? Match.player : this;

        // Shaft-space box the camera must keep in view: this car, plus the rival on the shared screen.
        bool TryGetShaftActionRegion(Transform world, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            bool any = IncludeCarInRegion(this, world, ref min, ref max);
            ElevatorManager other = MatchOpponent;
            // In the tutorial an idle CPU car would only widen the shot; frame it
            // only for the bump practice.
            bool frameOther = other != null && (!MenuManager.TutorialActive || !other.IsNpc
                || Match.IsTutorialCollisionParticipant(other));
            if (Match != null && Match.SharedShaftView && frameOther)
                any |= IncludeCarInRegion(other, world, ref min, ref max);
            return any;
        }

        static bool IncludeCarInRegion(ElevatorManager car, Transform world, ref Vector2 min, ref Vector2 max)
        {
            if (car == null || car.exteriorCar == null || !car.exteriorCar.gameObject.activeInHierarchy) return false;
            Vector3 centre = world.InverseTransformPoint(car.exteriorCar.TransformPoint(car.exteriorCollisionCenterOffset));
            Vector2 half = car.exteriorCollisionHalfSize;
            // Room for waiting riders beside the stop and speech bubbles above the cabin.
            Vector2 low = (Vector2)centre - half - new Vector2(5.5f, 2.6f);
            Vector2 high = (Vector2)centre + half + new Vector2(5.5f, 6.2f);
            // Lead the camera toward where the car is heading.
            Vector2 lead = Vector2.ClampMagnitude(car.ShaftRouteVelocity * .32f, 7f);
            low += Vector2.Min(lead, Vector2.zero);
            high += Vector2.Max(lead, Vector2.zero);
            min = Vector2.Min(min, low);
            max = Vector2.Max(max, high);
            return true;
        }

        // Smoothly chooses the centre and half-height the overview camera frames this frame.
        // Zooming out is quick so a car never leaves the screen; zooming in is slow and cinematic.
        void UpdateShaftActionZoom(Transform world, float dt, Vector2 fullCentre, float fullHalfHeight,
            float fullHalfWidth, float usableAspect, out Vector2 centre, out float halfHeight)
        {
            float wideHalfHeight = Mathf.Max(fullHalfHeight, fullHalfWidth / Mathf.Max(.1f, usableAspect));
            Vector2 targetCentre = fullCentre;
            float targetHalf = wideHalfHeight;
            if (ShaftActionZoomLive && TryGetShaftActionRegion(world, out Vector2 min, out Vector2 max))
            {
                Vector2 regionHalf = (max - min) * .5f;
                targetHalf = Mathf.Clamp(Mathf.Max(regionHalf.y, regionHalf.x / Mathf.Max(.1f, usableAspect),
                    shaftZoomMinHalfHeight), 1f, wideHalfHeight);
                targetCentre = (min + max) * .5f;
            }

            // With the zoom switched off the wide frame is static: no smoothing needed.
            if (!shaftActionZoom || shaftZoomFrame < Time.frameCount - 2 || shaftZoomHalfHeight <= 0f)
            {
                shaftZoomCentre = targetCentre;
                shaftZoomHalfHeight = targetHalf;
                shaftZoomCentreVelocity = Vector2.zero;
                shaftZoomHalfHeightVelocity = 0f;
            }
            else if (dt > 0f)
            {
                float zoomTime = targetHalf > shaftZoomHalfHeight ? .26f : .75f;
                shaftZoomHalfHeight = Mathf.SmoothDamp(shaftZoomHalfHeight, targetHalf,
                    ref shaftZoomHalfHeightVelocity, zoomTime, Mathf.Infinity, dt);
                shaftZoomCentre = Vector2.SmoothDamp(shaftZoomCentre, targetCentre,
                    ref shaftZoomCentreVelocity, .28f, Mathf.Infinity, dt);
            }
            shaftZoomFrame = Time.frameCount;

            // A hit or a big delivery briefly punches the camera in.
            shaftZoomPunch = Mathf.MoveTowards(shaftZoomPunch, 0f, Mathf.Max(0f, dt) * 2.6f);
            float punch = Mathf.Sin(shaftZoomPunch * Mathf.PI * .5f);
            halfHeight = Mathf.Min(shaftZoomHalfHeight * (1f - .075f * punch), wideHalfHeight);

            // Never show past the playable shaft: clamp the framed box inside it.
            centre = shaftZoomCentre;
            float spareY = fullHalfHeight - halfHeight;
            centre.y = spareY > 0f ? Mathf.Clamp(centre.y, fullCentre.y - spareY, fullCentre.y + spareY) : fullCentre.y;
            float spareX = fullHalfWidth + 4f - halfHeight * usableAspect;
            centre.x = spareX > 0f ? Mathf.Clamp(centre.x, fullCentre.x - spareX, fullCentre.x + spareX) : fullCentre.x;
        }

        internal void PunchShaftZoom(float amount)
        {
            ElevatorManager owner = ShaftCameraOwner;
            if (owner != null) owner.shaftZoomPunch = Mathf.Max(owner.shaftZoomPunch, Mathf.Clamp01(amount));
        }

        // ---------- Squash and stretch ----------
        // Runs right before LateUpdate places the car. Only while the shaft camera
        // draws the car: the cabin camera rides inside it and must not wobble.
        void ApplyCarSquash(ref Vector3 carLocal, float dt)
        {
            UpdateMotorSound();
            if (exteriorCar == null) return;
            if (!exteriorCarHomeScaleKnown)
            {
                exteriorCarHomeScale = exteriorCar.localScale;
                exteriorCarHomeScaleKnown = true;
            }
            bool allowed = carSquashStrength > 0f && (eye == null || !eye.enabled);
            if (!allowed)
            {
                carSquash = carSquashVelocity = Vector2.zero;
                exteriorCar.localScale = exteriorCarHomeScale;
                return;
            }

            if (dt > 0f)
            {
                DetectJuiceEvents();
                // Moving fast stretches the car along its travel direction.
                Vector2 velocity = ShaftRouteVelocity;
                float speed = Mathf.Clamp01(velocity.magnitude / 26f);
                bool sideways = Mathf.Abs(velocity.x) > Mathf.Abs(velocity.y);
                float stretch = .085f * speed;
                Vector2 target = sideways ? new Vector2(stretch, -stretch * .7f) : new Vector2(-stretch * .7f, stretch);
                // Semi-implicit spring: underdamped so landings wobble like jelly.
                float step = Mathf.Min(dt, 1f / 30f);
                carSquashVelocity += ((target - carSquash) * 190f - carSquashVelocity * 11f) * step;
                carSquash += carSquashVelocity * step;
                carSquash = Vector2.Max(Vector2.Min(carSquash, Vector2.one * .32f), Vector2.one * -.32f);
            }

            Vector2 s = carSquash * carSquashStrength;
            exteriorCar.localScale = Vector3.Scale(exteriorCarHomeScale, new Vector3(1f + s.x, 1f + s.y, 1f + s.x));
            // Keep the car's feet on the floor: squash around the bottom, not the pivot.
            float parentScaleY = exteriorCar.parent != null ? Mathf.Abs(exteriorCar.parent.lossyScale.y) : 1f;
            float bottom = exteriorCollisionCenterOffset.y - exteriorCollisionHalfSize.y
                / Mathf.Max(.01f, Mathf.Abs(exteriorCarHomeScale.y) * parentScaleY);
            carLocal.y -= bottom * exteriorCarHomeScale.y * s.y;
        }

        // The motor hum follows this car's speed (live, unpaused travel only).
        void UpdateMotorSound()
        {
            SfxManager sfx = SfxManager.Instance;
            if (sfx == null || round == null) return;
            bool live = phase == Phase.Moving && !paused && !MenuManager.IsOpen
                && (Match == null || !Match.Paused) && !round.Finished;
            float speed = live ? Mathf.Clamp01(ShaftRouteVelocity.magnitude / (maximumTravelSpeed * ShaftFloorHeight)) : 0f;
            sfx.UpdateMotor(Seat, speed, live && boostHeld, railRiding, IsNpc ? .5f : 1f);
        }

        void AddCarSquashImpulse(Vector2 impulse)
        {
            carSquashVelocity += impulse;
        }

        // Phase changes and boost presses that deserve a little bounce or sound.
        void DetectJuiceEvents()
        {
            if (phase != juicePreviousPhase)
            {
                if (phase == Phase.Opening && juicePreviousPhase == Phase.Docking)
                {
                    // Landing: squash down, puff dust from under the car.
                    AddCarSquashImpulse(new Vector2(2.1f, -2.9f));
                    EmitDockPuff();
                    if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayBoing(.34f);
                }
                else if (phase == Phase.Moving && juicePreviousPhase == Phase.Closing)
                    AddCarSquashImpulse(new Vector2(-1.1f, 1.6f));
                juicePreviousPhase = phase;
            }
            bool boosting = boostHeld && phase == Phase.Moving && Mathf.Abs(travelVelocity) + Mathf.Abs(railVelocity) > .1f;
            if (boosting && !juicePreviousBoost)
            {
                Vector2 velocity = ShaftRouteVelocity;
                AddCarSquashImpulse(Mathf.Abs(velocity.x) > Mathf.Abs(velocity.y)
                    ? new Vector2(2.2f, -1.4f) : new Vector2(-1.4f, 2.2f));
                if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayBoostWhoosh(.5f);
            }
            juicePreviousBoost = boosting;
        }

        internal void JuiceCollision(float strength)
        {
            AddCarSquashImpulse(new Vector2(2.6f, -2.4f) * Mathf.Clamp(strength, .3f, 1.6f));
            EmitPuffBurst(CarFeetWorld() + Vector3.up * 1.2f, 7, new Color32(255, 241, 214, 255), 3.8f);
        }

        // ---------- Particles ----------
        bool JuiceVisible => juiceParticleAmount > 0f && exteriorCar != null && ShaftCameraOwner != null
            && ShaftCameraOwner.exteriorCamera != null && ShaftCameraOwner.exteriorCamera.enabled;

        Vector3 CarFeetWorld()
        {
            if (exteriorCar == null) return transform.position;
            Vector3 local = exteriorCollisionCenterOffset;
            local.y -= exteriorCollisionHalfSize.y / Mathf.Max(.01f, Mathf.Abs(exteriorCar.lossyScale.y));
            return exteriorCar.TransformPoint(local);
        }

        Vector3 CarTopWorld()
        {
            if (exteriorCar == null) return transform.position;
            Vector3 local = exteriorCollisionCenterOffset;
            local.y += exteriorCollisionHalfSize.y / Mathf.Max(.01f, Mathf.Abs(exteriorCar.lossyScale.y));
            return exteriorCar.TransformPoint(local);
        }

        void EnsureJuiceParticles()
        {
            if (confettiParticles != null && puffParticles != null) return;
            Transform parent = exteriorCar != null && exteriorCar.parent != null ? exteriorCar.parent : transform;
            // Same layer as the match collision sparks: drawn by the shaft camera.
            const int layer = 31;
            if (confettiParticles == null)
                confettiParticles = CreateJuiceSystem("Juice confetti", parent, layer, false, out confettiMaterial);
            if (puffParticles == null)
                puffParticles = CreateJuiceSystem("Juice puffs", parent, layer, true, out puffMaterial);
        }

        ParticleSystem CreateJuiceSystem(string name, Transform parent, int layer, bool soft, out Material material)
        {
            var visual = new GameObject(name);
            visual.SetActive(false);
            visual.layer = layer;
            visual.transform.SetParent(parent, false);
            var particles = visual.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = soft ? 120 : 260;
            main.gravityModifier = soft ? -.05f : 1.15f;
            main.useUnscaledTime = false;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;

            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                soft ? new[] { new GradientAlphaKey(.85f, 0f), new GradientAlphaKey(.6f, .45f), new GradientAlphaKey(0f, 1f) }
                     : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = soft
                ? new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .55f, 1f, 1.35f))
                : new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                    new Keyframe(0f, .2f), new Keyframe(.12f, 1.15f), new Keyframe(.3f, 1f), new Keyframe(1f, .65f)));

            if (!soft)
            {
                var spin = particles.rotationOverLifetime;
                spin.enabled = true;
                spin.z = new ParticleSystem.MinMaxCurve(-9f, 9f);
                // Paper flutters: air drag stops the burst and lets it drift down.
                var drag = particles.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.limit = 30f;
                drag.drag = 2.4f;
                drag.multiplyDragByParticleSize = false;
                drag.multiplyDragByParticleVelocity = true;
            }

            var particleRenderer = particles.GetComponent<ParticleSystemRenderer>();
            particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            particleRenderer.sortingFudge = -10f;
            material = CreateJuiceMaterial(name, soft);
            if (material != null) particleRenderer.sharedMaterial = material;
            visual.SetActive(true);
            return particles;
        }

        Material CreateJuiceMaterial(string name, bool soft)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            bool urp = shader != null;
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) return null;
            var material = new Material(shader) { name = "Runtime " + name };
            if (urp)
            {
                // Transparent, alpha blended, so bursts fade out instead of popping.
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            if (soft)
            {
                puffTexture ??= CreatePuffTexture();
                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", puffTexture);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", puffTexture);
            }
            return material;
        }

        static Texture2D CreatePuffTexture()
        {
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Runtime soft puff",
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2f - 1f, dy = (y + .5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        int JuiceCount(int count) => Mathf.Max(0, Mathf.RoundToInt(count * juiceParticleAmount));

        Color confettiTint = Color.clear;

        void EmitConfetti(Vector3 position, int count, float power)
        {
            if (!JuiceVisible) return;
            EnsureJuiceParticles();
            if (confettiParticles == null) return;
            count = JuiceCount(count);
            for (int i = 0; i < count; i++)
            {
                // A fountain: mostly upward, fanned out to both sides.
                float angle = Random.Range(25f, 155f) * Mathf.Deg2Rad;
                float speed = Random.Range(8f, 17f) * power;
                var piece = new ParticleSystem.EmitParams
                {
                    position = position + new Vector3(Random.Range(-1f, 1f), Random.Range(-.3f, .6f), -1.2f),
                    velocity = new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed, Random.Range(-1f, 1f)),
                    startLifetime = Random.Range(1.05f, 1.6f),
                    startSize = Random.Range(.32f, .58f),
                    rotation = Random.Range(0f, 360f),
                    // Half the pieces take the delivered passenger's colour when known.
                    startColor = confettiTint.a > 0f && i % 2 == 0 ? confettiTint
                        : ConfettiColours[Random.Range(0, ConfettiColours.Length)]
                };
                confettiParticles.Emit(piece, 1);
            }
        }

        void EmitPuffBurst(Vector3 position, int count, Color colour, float speed)
        {
            if (!JuiceVisible) return;
            EnsureJuiceParticles();
            if (puffParticles == null) return;
            count = JuiceCount(count);
            for (int i = 0; i < count; i++)
            {
                float angle = (i + Random.value * .6f) / Mathf.Max(1, count) * Mathf.PI * 2f;
                var puff = new ParticleSystem.EmitParams
                {
                    position = position + new Vector3(0f, 0f, -1.4f),
                    velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * .45f + .25f, 0f) * speed * Random.Range(.7f, 1.2f),
                    startLifetime = Random.Range(.38f, .62f),
                    startSize = Random.Range(1f, 1.7f),
                    startColor = colour
                };
                puffParticles.Emit(puff, 1);
            }
        }

        void EmitDockPuff()
        {
            if (!JuiceVisible) return;
            EnsureJuiceParticles();
            if (puffParticles == null) return;
            Vector3 feet = CarFeetWorld();
            int count = JuiceCount(10);
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                var puff = new ParticleSystem.EmitParams
                {
                    position = feet + new Vector3(side * Random.Range(.6f, 1.6f), .25f, -1.4f),
                    velocity = new Vector3(side * Random.Range(3.5f, 6.5f), Random.Range(.4f, 1.6f), 0f),
                    startLifetime = Random.Range(.35f, .55f),
                    startSize = Random.Range(.8f, 1.4f),
                    startColor = new Color32(255, 246, 228, 255)
                };
                puffParticles.Emit(puff, 1);
            }
        }

        void EmitSparkles(Vector3 position, int count, Color colour)
        {
            if (!JuiceVisible) return;
            EnsureJuiceParticles();
            if (puffParticles == null) return;
            count = JuiceCount(count);
            for (int i = 0; i < count; i++)
            {
                var sparkle = new ParticleSystem.EmitParams
                {
                    position = position + new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(-.5f, 1.2f), -1.6f),
                    velocity = new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(2.5f, 5f), 0f),
                    startLifetime = Random.Range(.5f, .8f),
                    startSize = Random.Range(.35f, .65f),
                    startColor = colour
                };
                puffParticles.Emit(sparkle, 1);
            }
        }

        // ---------- Event hooks (called from boarding / delivery code) ----------
        void JuiceBoarding(Rider rider)
        {
            // Picking someone up calms the Boss a little (see ElevatorManager.Performance.cs).
            NudgeJobSecurity(.2f);
            ApplyBoardingAbility(rider);
            AddCarSquashImpulse(new Vector2(1.1f, -1.3f));
            // Each passenger sparkles in their own colour as they hop aboard.
            EmitSparkles(CarTopWorld(), 9, rider != null ? PassengerAbilityAccent(rider) : (Color)new Color32(255, 232, 140, 255));
            if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayPop(.42f);
        }

        void JuiceDelivery(OffboardResult result, int points, int combo)
        {
            if (result == OffboardResult.Happy && points > 0)
            {
                int pieces = 26 + Mathf.Min(combo, 6) * 8;
                EmitConfetti(CarTopWorld(), pieces, 1f + Mathf.Min(combo, 5) * .06f);
                AddCarSquashImpulse(new Vector2(-1.6f, 2.4f));
                PunchShaftZoom(combo > 1 ? .7f : .4f);
                if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayComboCoin(Mathf.Max(1, combo), .62f);
            }
            else if (points > 0)
            {
                EmitSparkles(CarTopWorld(), 6, new Color32(255, 232, 140, 255));
                AddCarSquashImpulse(new Vector2(-.8f, 1.2f));
            }
            else
            {
                EmitPuffBurst(CarTopWorld(), 8, new Color32(120, 126, 140, 255), 4.5f);
                AddCarSquashImpulse(new Vector2(1.8f, -1.6f));
            }
        }

        // A finished tutorial step: a little confetti pop on the car and a rising chime.
        internal void CelebrateTutorialStep(int completedSteps)
        {
            EmitConfetti(CarTopWorld(), 16, .75f);
            AddCarSquashImpulse(new Vector2(-1.2f, 1.8f));
            if ((!IsNpc) || CrazyElevator.Trailer.TrailerHooks.Active) SfxManager.Instance?.PlayComboCoin(Mathf.Clamp(completedSteps, 1, 8), .5f);
        }

        // ---------- Shared camera: off-screen objective pointers ----------
        internal void DrawSharedEdgePointer(Rect view, Vector3 worldPoint, string label, bool vip)
        {
            if (exteriorCamera == null || exteriorCar == null || calloutNumber == null) return;
            Vector3 screen = exteriorCamera.WorldToScreenPoint(worldPoint);
            Vector2 target = new Vector2(screen.x, Screen.height - screen.y);
            float size = MenuPresentation.GameplayHudScale(view.width, view.height);
            DrawEdgePointer(view, size, target, screen.z > 0f, label, vip);
        }

        void ReleaseJuice()
        {
            if (confettiParticles != null) Destroy(confettiParticles.gameObject);
            if (puffParticles != null) Destroy(puffParticles.gameObject);
            if (confettiMaterial != null) Destroy(confettiMaterial);
            if (puffMaterial != null) Destroy(puffMaterial);
            if (puffTexture != null) Destroy(puffTexture);
        }
    }
}
