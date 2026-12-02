using System.Collections.Generic;
using UnityEngine;

namespace CrazyElevator.Managers
{
    // Pooled one-shot SFX. Elevator-owned clips (ding etc.) still live on ElevatorManager.
    [DefaultExecutionOrder(-900)]
    public sealed class SfxManager : MonoBehaviour
    {
        public static SfxManager Instance { get; private set; }

        [SerializeField, Range(1, 16)] int poolSize = 8;
        [SerializeField, Range(0f, 1f)] float sfxVolume = .65f;
        [Header("Menu and round")]
        [SerializeField] AudioClip menuMove, menuConfirm, characterSelect, guideStep, rouletteSpin;
        [Tooltip("Off: the world roulette uses generated ratchet ticks synced to the wheel and a bell chord when it lands. On: the authored World Roulette clip.")]
        [SerializeField] bool useAuthoredRouletteClip;
        [SerializeField] AudioClip[] countdownNumbers;
        [SerializeField] AudioClip roundStart, finalWarning, crashLayer;
        [SerializeField] AudioClip[] secondSeatCheers;
        [Header("Passengers")]
        [SerializeField] AudioClip grandma, babyLaugh, boss, bouncer, trio, diver, handyman;
        [SerializeField] AudioClip fairy, goblin, mushroom, astronaut, alien;
        [Header("World effects")]
        [SerializeField] AudioClip underwaterBubbles, spaceMovement, vines, fairyShine, ufo;
        [Header("UI sounds")]
        [SerializeField] AudioClip worldShuffle;
        [SerializeField] AudioClip mainMenu;
        [SerializeField] AudioClip pointsAwarded;
        [SerializeField] AudioClip characterSwitch;
        [SerializeField] AudioClip characterConfirm;

        public void PlayWorldShuffle() => PlaySfx(worldShuffle);
        internal bool HasWorldShuffle => worldShuffle != null;
        public void PlayMainMenu() => PlaySfx(mainMenu);
        public void PlayPointsAwarded() => PlaySfx(pointsAwarded);
        public void PlayCharacterSwitch() => PlaySfx(characterSwitch);
        public void PlayCharacterConfirm() => PlaySfx(characterConfirm);

        readonly Queue<AudioSource> idle = new Queue<AudioSource>();
        readonly List<AudioSource> all = new List<AudioSource>();
        AudioClip worldLocked, rouletteLock, trackTurn, warp;
        readonly AudioClip[] rouletteTicks = new AudioClip[6];
        // Generated game-feel cues (see the "Game feel" section below).
        AudioClip boing, pop, boostWhoosh;
        readonly AudioClip[] comboCoins = new AudioClip[8];
        AudioSource ambience;
        bool finalWarningPlayed;

        void Awake()
        {
            // Scene object in Main — do not spawn a hidden runtime singleton.
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            for (int i = 0; i < poolSize; i++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
                source.volume = sfxVolume;
                idle.Enqueue(source);
                all.Add(source);
            }
            ambience = gameObject.AddComponent<AudioSource>();
            ambience.playOnAwake = false;
            ambience.loop = true;
            ambience.volume = 0f;
        }

        void LateUpdate()
        {
            FadeIdleMotors();
            GameManager session = GameManager.Instance;
            ElevatorManager player = session != null ? session.Player : null;
            bool live = player != null && !MenuManager.IsOpen && !MenuManager.TutorialActive
                && !player.IntroPlaying && !player.CountdownPlaying && !player.ShiftFinished
                && !player.DimensionRevealActive && player.Match?.DimensionRevealActive != true;
            if (session == null || session.MainTimer > GameManager.FinalCountdownSeconds)
                finalWarningPlayed = false;
            bool audible = live && !session.IsPaused && !session.AbilityIntroActive;
            if (audible && !finalWarningPlayed && session.MainTimer > 0f
                && session.MainTimer <= GameManager.FinalCountdownSeconds)
            {
                finalWarningPlayed = true;
                PlaySfx(finalWarning, .52f);
            }
            AudioClip atmosphere = audible ? session.ActiveDimension switch
            {
                2 => underwaterBubbles,
                4 => spaceMovement,
                _ => null
            } : null;
            float motion = audible ? Mathf.Clamp01(player.ShaftRouteVelocity.magnitude / 16f) : 0f;
            float target = atmosphere == null ? 0f : atmosphere == underwaterBubbles
                ? sfxVolume * (.08f + .06f * motion) : sfxVolume * .14f * motion;
            if (atmosphere != null && ambience.clip != atmosphere)
            {
                ambience.clip = atmosphere;
                ambience.volume = 0f;
                ambience.Play();
            }
            if (atmosphere != null && !ambience.isPlaying) ambience.Play();
            ambience.volume = Mathf.MoveTowards(ambience.volume, target, CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime * .35f);
            if (atmosphere == null && ambience.volume <= 0f && ambience.isPlaying) ambience.Stop();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (AudioClip tick in rouletteTicks) if (tick != null) Destroy(tick);
            if (worldLocked != null) Destroy(worldLocked);
            if (rouletteLock != null) Destroy(rouletteLock);
            if (trackTurn != null) Destroy(trackTurn);
            if (warp != null) Destroy(warp);
            if (boing != null) Destroy(boing);
            if (pop != null) Destroy(pop);
            if (boostWhoosh != null) Destroy(boostWhoosh);
            if (splat != null) Destroy(splat);
            if (startStinger != null) Destroy(startStinger);
            if (laneSwish != null) Destroy(laneSwish);
            if (rageQuit != null) Destroy(rageQuit);
            foreach (AudioClip grumble in grumbles) if (grumble != null) Destroy(grumble);
            if (motorLoop != null) Destroy(motorLoop);
            if (starBonk != null) Destroy(starBonk);
            foreach (AudioClip coin in comboCoins) if (coin != null) Destroy(coin);
        }

        // ---------- Game feel ----------
        // Small, cute, generated cues. Each is created once on first use.

        AudioClip splat, starBonk;

        // Wet ink splat for Inky's trick.
        internal void PlaySplat(float volume)
        {
            splat ??= Synth("Juice ink splat", .38f, (t, p) =>
            {
                float body = Mathf.Sin(p(150f - 90f * t)) * Mathf.Exp(-t * 16f) * .55f;
                float wet = Noise(t) * Mathf.Exp(-t * 11f) * .45f * (.6f + .4f * Mathf.Sin(t * 260f));
                return body + wet;
            });
            PlaySfx(splat, volume);
        }

        // Falling whistle, then a cartoon bonk, for Cosmo's star.
        internal void PlayStarBonk(float volume)
        {
            starBonk ??= Synth("Juice star bonk", .62f, (t, p) =>
            {
                if (t < .3f)
                    return Mathf.Sin(p(1800f - 3200f * t)) * .28f * (t / .3f);
                float k = t - .3f;
                return (Mathf.Sin(p(520f + 260f * Mathf.Exp(-k * 30f))) * .5f
                    + Mathf.Sin(p(520f) * 2.76f) * .14f) * Mathf.Exp(-k * 9f);
            });
            PlaySfx(starBonk, volume);
        }

        // Rubbery landing when the car docks.
        internal void PlayBoing(float volume)
        {
            boing ??= Synth("Juice boing", .3f, (t, p) =>
            {
                float pitch = 180f + 140f * Mathf.Exp(-t * 14f) + 26f * Mathf.Sin(t * 70f) * Mathf.Exp(-t * 9f);
                return (Mathf.Sin(p(pitch)) * .55f) * Mathf.Exp(-t * 9f);
            });
            PlaySfx(boing, volume);
        }

        // Bubbly pop when a passenger hops on.
        internal void PlayPop(float volume)
        {
            pop ??= Synth("Juice pop", .12f, (t, p) =>
                Mathf.Sin(p(420f + 1500f * t / .12f)) * Mathf.Exp(-t * 32f) * .6f);
            PlaySfx(pop, volume);
        }

        // Airy whoosh on pressing boost.
        internal void PlayBoostWhoosh(float volume)
        {
            boostWhoosh ??= Synth("Juice boost", .42f, (t, p) =>
            {
                float progress = t / .42f;
                float envelope = Mathf.Sin(Mathf.PI * Mathf.Pow(progress, .6f));
                float hiss = Noise(t) * .32f;
                float tone = Mathf.Sin(p(220f + 520f * progress)) * .18f;
                return (hiss + tone) * envelope;
            });
            PlaySfx(boostWhoosh, volume);
        }

        // Two-note coin chime. Each step of a quick delivery combo climbs a note.
        internal void PlayComboCoin(int combo, float volume)
        {
            int index = Mathf.Clamp(combo - 1, 0, comboCoins.Length - 1);
            if (comboCoins[index] == null)
            {
                // Major-pentatonic steps keep every combo note pleasant.
                int[] steps = { 0, 2, 4, 7, 9, 12, 14, 16 };
                float root = 988f * Mathf.Pow(2f, steps[index] / 12f);
                float second = root * 1.335f;
                comboCoins[index] = Synth("Juice coin " + (index + 1), .5f, (t, p) =>
                {
                    float first = t < .075f ? Mathf.Sin(2f * Mathf.PI * root * t) : 0f;
                    float later = t >= .075f ? Mathf.Sin(2f * Mathf.PI * second * (t - .075f))
                        * Mathf.Exp(-(t - .075f) * 7f) : 0f;
                    float sparkle = Mathf.Sin(2f * Mathf.PI * second * 2f * t) * Mathf.Exp(-t * 18f) * .12f;
                    return (first * .38f + later * .42f + sparkle) * Mathf.Min(1f, t / .004f);
                });
            }
            PlaySfx(comboCoins[index], volume);
        }

        static float Noise(float t)
        {
            float n = Mathf.Sin(t * 91345.13f) * 43758.5453f;
            return (n - Mathf.Floor(n)) * 2f - 1f;
        }

        // sample(t, phase) builds one sample; phase(hz) integrates a sweeping frequency.
        static AudioClip Synth(string name, float duration,
            System.Func<float, System.Func<float, float>, float> sample)
        {
            const int rate = 22050;
            var data = new float[Mathf.CeilToInt(rate * duration)];
            float phase = 0f;
            System.Func<float, float> advance = hz =>
            {
                phase += 2f * Mathf.PI * hz / rate;
                return phase;
            };
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float tail = Mathf.Clamp01((data.Length - i) / (rate * .01f));
                data[i] = Mathf.Clamp(sample(t, advance) * tail, -.9f, .9f);
            }
            AudioClip clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // A short wooden detent per card. Fast ticks stay light; the slow ones
        // near the end are lower and clearer, like a prize wheel losing speed.
        internal void PlayWorldSelectionTick(float progress = 0f)
        {
            progress = Mathf.Clamp01(progress);
            int index = Mathf.Clamp(Mathf.FloorToInt(progress * rouletteTicks.Length), 0, rouletteTicks.Length - 1);
            if (rouletteTicks[index] == null)
            {
                float blend = index / (float)(rouletteTicks.Length - 1);
                float pitch = Mathf.Lerp(680f, 280f, blend);
                rouletteTicks[index] = Synth("Roulette tick " + index, .04f, (t, p) =>
                {
                    float click = Noise(t + index * .17f) * Mathf.Exp(-t * 240f) * Mathf.Lerp(.18f, .08f, blend);
                    float wood = Mathf.Sin(p(pitch)) * Mathf.Exp(-t * 52f) * .62f;
                    float body = Mathf.Sin(2f * Mathf.PI * pitch * .5f * t) * Mathf.Exp(-t * 34f) * .28f;
                    return click + wood + body;
                });
            }
            PlaySfx(rouletteTicks[index], Mathf.Lerp(.3f, .56f, progress));
        }

        // The wheel seats on the chosen world: one peg, then a short fifth.
        internal void PlayRouletteLock()
        {
            rouletteLock ??= Synth("Roulette lock", .4f, (t, p) =>
            {
                float thunk = Mathf.Sin(p(156f)) * Mathf.Exp(-t * 16f) * .72f;
                float peg = Noise(t) * Mathf.Exp(-t * 80f) * .22f;
                float chime = 0f;
                if (t >= .05f)
                {
                    float k = t - .05f;
                    chime = (Mathf.Sin(2f * Mathf.PI * 523.25f * k) * .4f
                        + Mathf.Sin(2f * Mathf.PI * 784f * k) * .18f)
                        * Mathf.Exp(-k * 6.5f) * Mathf.Min(1f, k / .006f);
                }
                return thunk + peg + chime;
            });
            PlaySfx(rouletteLock, .64f);
        }

        // A bright bell arpeggio (C-E-G-C) when the wheel lands on a world.
        internal void PlayWorldSelected()
        {
            worldLocked ??= Synth("World selected chime", 1.15f, (t, p) =>
            {
                float[] notes = { 784f, 988f, 1175f, 1568f };
                float sum = 0f;
                for (int i = 0; i < notes.Length; i++)
                {
                    float start = i * .07f;
                    if (t < start) continue;
                    float k = t - start;
                    float bell = Mathf.Sin(2f * Mathf.PI * notes[i] * k) * .5f
                        + Mathf.Sin(2f * Mathf.PI * notes[i] * 2.01f * k) * .16f;
                    sum += bell * Mathf.Exp(-k * (3.2f + i * .4f)) * Mathf.Min(1f, k / .004f);
                }
                return sum * .34f;
            });
            PlaySfx(worldLocked, .72f);
        }

        // A mechanical clack-clack as the car switches between rail and track.
        internal void PlayTrackTurn()
        {
            trackTurn ??= Synth("Track junction clack", .16f, (t, p) =>
            {
                float hit(float at) => t >= at ? Mathf.Exp(-(t - at) * 90f) : 0f;
                float metal = Mathf.Sin(p(1350f)) * .35f + Noise(t) * .55f;
                float thunk = Mathf.Sin(2f * Mathf.PI * 140f * t) * .6f;
                return (metal * (hit(0f) + .7f * hit(.055f)) + thunk * Mathf.Exp(-t * 35f)) * .7f;
            });
            PlaySfx(trackTurn, .5f);
        }

        internal void PlayWarp()
        {
            warp ??= MotionCue("Shaft warp", .46f, 240f, 1140f, 1.5f);
            PlaySfx(warp, .9f);
        }

        // Returns the authored clip length when it drives the spin; 0 means the
        // caller ticks each step with PlayWorldSelectionTick instead.
        internal float StartRouletteSound()
        {
            if (!useAuthoredRouletteClip || rouletteSpin == null) return 0f;
            PlaySfx(rouletteSpin, .75f);
            return rouletteSpin.length;
        }

        internal void PlayMenuMove() => PlaySfx(menuMove, .38f);
        internal void PlayMenuConfirm() => PlaySfx(menuConfirm, .58f);
        internal void PlayCharacterSelect() => PlaySfx(characterSelect, .42f);
        internal void PlayGuideStep() => PlaySfx(guideStep, .52f);
        internal void PlayRoundStart()
        {
            PlaySfx(roundStart, .82f);
            PlayStartStinger();
        }

        // START! fanfare: a bright rising brass-like chord with a whoosh.
        AudioClip startStinger;
        internal void PlayStartStinger()
        {
            startStinger ??= Synth("Start stinger", 1.1f, (t, p) =>
            {
                float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
                float sum = 0f;
                for (int i = 0; i < notes.Length; i++)
                {
                    float start = i * .06f;
                    if (t < start) continue;
                    float k = t - start;
                    float f = notes[i];
                    // Odd harmonics give a brassy edge.
                    float tone = Mathf.Sin(2f * Mathf.PI * f * k) + .45f * Mathf.Sin(2f * Mathf.PI * f * 3f * k)
                        + .22f * Mathf.Sin(2f * Mathf.PI * f * 5f * k);
                    float envelope = Mathf.Min(1f, k / .015f) * Mathf.Exp(-k * 2.6f);
                    sum += tone * envelope;
                }
                float whoosh = Noise(t) * Mathf.Exp(-t * 7f) * .3f * Mathf.Min(1f, t / .04f);
                return sum * .13f + whoosh;
            });
            PlaySfx(startStinger, .7f);
        }

        // Riders grumbling after a bump: a low "hmph" that rises and roughens with anger.
        readonly AudioClip[] grumbles = new AudioClip[3];
        internal void PlayGrumble(int mood, float volume)
        {
            int index = Mathf.Clamp(mood, 1, 3) - 1;
            if (grumbles[index] == null)
            {
                float pitch = 150f + index * 55f;
                float rough = .15f + index * .2f;
                float length = .28f + index * .1f;
                grumbles[index] = Synth("Grumble " + (index + 1), length, (t, p) =>
                {
                    float progress = t / length;
                    float voice = Mathf.Sin(p(pitch * (1f + .25f * Mathf.Sin(progress * Mathf.PI)) ))
                        + .5f * Mathf.Sin(2f * Mathf.PI * pitch * 2.02f * t);
                    float growl = Noise(t) * rough * (.5f + .5f * Mathf.Sin(t * 180f));
                    return (voice * .35f + growl) * Mathf.Sin(progress * Mathf.PI);
                });
            }
            PlaySfx(grumbles[index], volume);
        }

        // A rider storming out: an angry yell sliding down, then a door slam.
        AudioClip rageQuit;
        internal void PlayRageQuit(float volume)
        {
            rageQuit ??= Synth("Rage quit", .75f, (t, p) =>
            {
                float yell = t < .45f ? (Mathf.Sin(p(520f - 380f * t)) * .45f + Noise(t) * .18f)
                    * Mathf.Sin(t / .45f * Mathf.PI) : 0f;
                float slamTime = t - .45f;
                float slam = slamTime >= 0f ? (Mathf.Sin(2f * Mathf.PI * (90f - 40f * slamTime) * slamTime) * .9f
                    + Noise(t) * .6f) * Mathf.Exp(-slamTime * 18f) : 0f;
                return yell + slam;
            });
            PlaySfx(rageQuit, volume);
        }

        // Bubbles' bubble gun: a quick rising bloop-bloop-bloop.
        AudioClip bubbleShot;
        internal void PlayBubbleShot(float volume)
        {
            bubbleShot ??= Synth("Bubble shot", .42f, (t, p) =>
            {
                float sum = 0f;
                for (int i = 0; i < 3; i++)
                {
                    float k = t - i * .1f;
                    if (k < 0f) continue;
                    sum += Mathf.Sin(2f * Mathf.PI * (380f + i * 120f + 900f * k) * k) * Mathf.Exp(-k * 22f);
                }
                return sum * .45f;
            });
            PlaySfx(bubbleShot, volume);
        }

        // Quick swish when changing between the two centre lanes.
        AudioClip laneSwish;
        internal void PlayLaneSwish(float volume)
        {
            laneSwish ??= Synth("Lane swish", .2f, (t, p) =>
            {
                float progress = t / .2f;
                return (Noise(t) * .5f + Mathf.Sin(p(380f + 900f * progress)) * .2f) * Mathf.Sin(progress * Mathf.PI);
            });
            PlaySfx(laneSwish, volume);
        }

        // ---------- Motor hum ----------
        // One looping electric hum per car. Pitch and volume follow speed, and
        // boosting adds a whine. Fades out if the car stops reporting (menus).
        readonly AudioSource[] motorSources = new AudioSource[2];
        readonly float[] motorUpdatedAt = { -10f, -10f };
        AudioClip motorLoop;

        internal void UpdateMotor(int seat, float speed01, bool boosting, bool rail, float loudness)
        {
            if (seat < 0 || seat >= motorSources.Length) return;
            if (motorSources[seat] == null)
            {
                motorLoop ??= CreateMotorLoop();
                var source = gameObject.AddComponent<AudioSource>();
                source.clip = motorLoop;
                source.loop = true;
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.volume = 0f;
                source.Play();
                motorSources[seat] = source;
            }
            AudioSource motor = motorSources[seat];
            float target = speed01 <= .01f ? 0f : sfxVolume * loudness * (.05f + .16f * speed01 + (boosting ? .05f : 0f));
            float pitch = .72f + .55f * speed01 + (boosting ? .18f : 0f) + (rail ? .06f : 0f);
            float dt = CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime;
            motor.volume = Mathf.MoveTowards(motor.volume, target, dt * .9f);
            motor.pitch = Mathf.MoveTowards(motor.pitch, pitch, dt * 2.2f);
            motorUpdatedAt[seat] = CrazyElevator.Trailer.TrailerTime.UnscaledTime;
            if (!motor.isPlaying) motor.Play();
        }

        void FadeIdleMotors()
        {
            for (int i = 0; i < motorSources.Length; i++)
            {
                AudioSource motor = motorSources[i];
                if (motor == null || CrazyElevator.Trailer.TrailerTime.UnscaledTime - motorUpdatedAt[i] < .15f) continue;
                motor.volume = Mathf.MoveTowards(motor.volume, 0f, CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime * 1.5f);
            }
        }

        // A seamless 2 s loop: every partial completes whole cycles.
        static AudioClip CreateMotorLoop()
        {
            const int rate = 22050;
            const float seconds = 2f;
            var data = new float[Mathf.RoundToInt(rate * seconds)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float wobble = 1f + .12f * Mathf.Sin(2f * Mathf.PI * 6f * t);
                float hum = Mathf.Sin(2f * Mathf.PI * 82.5f * t) * .5f + Mathf.Sin(2f * Mathf.PI * 165f * t) * .28f
                    + Mathf.Sin(2f * Mathf.PI * 247.5f * t) * .14f;
                float whir = Mathf.Sin(2f * Mathf.PI * 660f * t) * .05f + Mathf.Sin(2f * Mathf.PI * 990f * t) * .03f;
                data[i] = (hum * wobble + whir) * .45f;
            }
            AudioClip clip = AudioClip.Create("Elevator motor hum", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
        internal void PlayCrashLayer() => PlaySfx(crashLayer, .45f);
        internal void PlayVines() => PlaySfx(vines, .68f);
        internal void PlayFairyShine() => PlaySfx(fairyShine, .50f);
        internal void PlayUfo() => PlaySfx(ufo, .60f);

        internal void PlayCountdownNumber(int number)
        {
            int index = number - 1;
            if (countdownNumbers != null && index >= 0 && index < countdownNumbers.Length)
                PlaySfx(countdownNumbers[index], .76f);
        }

        internal bool PlaySecondSeatCheer(int index, float volume)
        {
            if (secondSeatCheers == null || secondSeatCheers.Length == 0) return false;
            AudioClip clip = secondSeatCheers[index % secondSeatCheers.Length];
            PlaySfx(clip, volume);
            return clip != null;
        }

        internal bool PlayPassengerVoice(string kind, float volume)
        {
            AudioClip clip = kind switch
            {
                "ELDERLY" => grandma,
                "PREGNANT" => babyLaugh,
                "BOSS" => boss,
                "BOUNCER" => bouncer,
                "GROUP" => trio,
                "DIVER" => diver,
                "HANDYMAN" => handyman,
                "FAIRY" => fairy,
                "GOBLIN" => goblin,
                "MUSHROOM" => mushroom,
                "ASTRONAUT" => astronaut,
                "ALIEN" => alien,
                "OCTOPUS" => diver,
                "THIEF" => goblin,
                "COMET" => astronaut,
                "COFFEE" => boss,
                "BUBBLER" => diver,
                "CUPID" => fairy,
                "ROBOT" => astronaut,
                "POPSTAR" => alien,
                _ => null
            };
            PlaySfx(clip, volume);
            return clip != null;
        }

        static AudioClip MotionCue(string name, float duration, float startHz, float endHz, float overtone)
        {
            const int rate = 22050;
            var samples = new float[Mathf.CeilToInt(rate * duration)];
            float phase = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float progress = i / (float)(samples.Length - 1);
                phase += 2f * Mathf.PI * Mathf.Lerp(startHz, endHz, progress) / rate;
                float envelope = Mathf.Min(1f, i / (rate * .006f)) * Mathf.Pow(1f - progress, 1.6f);
                samples[i] = (Mathf.Sin(phase) * .51f + Mathf.Sin(phase * overtone) * .16f) * envelope;
            }
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void PlaySfx(AudioClip clip, float volumeScale = 1f)
        {
            if (clip == null) return;
            AudioSource source = idle.Count > 0 ? idle.Dequeue() : all[0];
            CrazyElevator.Trailer.TrailerDirector.OnSfx(clip, Mathf.Clamp01(volumeScale) * source.volume);
            source.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
            if (!idle.Contains(source)) idle.Enqueue(source);
        }
    }
}
