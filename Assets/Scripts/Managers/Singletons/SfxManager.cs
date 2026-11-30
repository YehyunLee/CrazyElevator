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
        [SerializeField] AudioClip[] countdownNumbers;
        [SerializeField] AudioClip roundStart, finalWarning, crashLayer;
        [SerializeField] AudioClip[] secondSeatCheers;
        [Header("Passengers")]
        [SerializeField] AudioClip grandma, babyLaugh, boss, bouncer, trio, diver, handyman;
        [SerializeField] AudioClip fairy, goblin, mushroom, astronaut, alien;
        [Header("World effects")]
        [SerializeField] AudioClip underwaterBubbles, spaceMovement, vines, fairyShine, ufo;
        readonly Queue<AudioSource> idle = new Queue<AudioSource>();
        readonly List<AudioSource> all = new List<AudioSource>();
        AudioClip worldTick, worldLocked, trackTurn, warp;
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
            ambience.volume = Mathf.MoveTowards(ambience.volume, target, Time.unscaledDeltaTime * .35f);
            if (atmosphere == null && ambience.volume <= 0f && ambience.isPlaying) ambience.Stop();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (worldTick != null) Destroy(worldTick);
            if (worldLocked != null) Destroy(worldLocked);
            if (trackTurn != null) Destroy(trackTurn);
            if (warp != null) Destroy(warp);
            if (boing != null) Destroy(boing);
            if (pop != null) Destroy(pop);
            if (boostWhoosh != null) Destroy(boostWhoosh);
            if (splat != null) Destroy(splat);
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

        internal void PlayWorldSelectionTick()
        {
            worldTick ??= MotionCue("World selection tick", .055f, 850f, 490f, 2f);
            PlaySfx(worldTick, .55f);
        }

        internal void PlayWorldSelected()
        {
            worldLocked ??= MotionCue("World selected", .36f, 440f, 880f, 1.5f);
            PlaySfx(worldLocked, .82f);
        }

        internal void PlayTrackTurn()
        {
            trackTurn ??= MotionCue("Track junction", .095f, 275f, 170f, 2.4f);
            PlaySfx(trackTurn, .46f);
        }

        internal void PlayWarp()
        {
            warp ??= MotionCue("Shaft warp", .46f, 240f, 1140f, 1.5f);
            PlaySfx(warp, .9f);
        }

        internal float StartRouletteSound()
        {
            PlaySfx(rouletteSpin, .75f);
            return rouletteSpin != null ? rouletteSpin.length : 0f;
        }

        internal void PlayMenuMove() => PlaySfx(menuMove, .38f);
        internal void PlayMenuConfirm() => PlaySfx(menuConfirm, .58f);
        internal void PlayCharacterSelect() => PlaySfx(characterSelect, .42f);
        internal void PlayGuideStep() => PlaySfx(guideStep, .52f);
        internal void PlayRoundStart() => PlaySfx(roundStart, .82f);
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
            source.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
            if (!idle.Contains(source)) idle.Enqueue(source);
        }
    }
}
