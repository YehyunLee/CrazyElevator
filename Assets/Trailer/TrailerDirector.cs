using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using CrazyElevator.Managers;
using CrazyElevator.Match;
using CrazyElevator.Shared;
using Debug = UnityEngine.Debug;

namespace CrazyElevator.Trailer
{
    // Films one CPU-vs-CPU round from several cameras at once, without the HUD.
    // Every camera renders into its own RenderTexture, which is piped to ffmpeg.
    // Game time advances a fixed 1/fps per frame, so the footage is smooth and
    // the same seed replays the same round. Sound effects are logged per frame
    // (and their clips saved) so the edit can rebuild them in sync.
    [DefaultExecutionOrder(30000)]
    public sealed class TrailerDirector : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static TrailerDirector instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!TrailerHooks.Active) return;
            TrailerConfig cfg = TrailerHooks.Config;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = 1f / Mathf.Max(1, cfg.fps);
            UnityEngine.Random.InitState(cfg.seed);
            PlayerPrefs.SetInt("CrazyElevator.DimensionPool.Version", 1);
            PlayerPrefs.SetInt("CrazyElevator.DimensionPool.Mask", 1 << Mathf.Clamp(cfg.world, 0, 4));
            PlayerPrefs.SetInt("CrazyElevator.AbilityCutaways.Enabled", cfg.cutaways ? 1 : 0);
            PlayerPrefs.Save();
            Directory.CreateDirectory(cfg.outDir);
            var go = new GameObject("Trailer Director");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<TrailerDirector>();
        }

        // ElevatorMatch.StartMatch calls this after the series resets: fixed world and round.
        public static void PrepareMatch(GameManager session)
        {
            if (!TrailerHooks.Active || session == null) return;
            TrailerConfig cfg = TrailerHooks.Config;
            UnityEngine.Random.InitState(cfg.seed);
            var progress = (MatchProgress)typeof(GameManager).GetField("matchProgress", Any).GetValue(session);
            progress.SetDimensionOrder(new[] { Mathf.Clamp(cfg.world, 0, 4) });
            for (int i = 1; i < cfg.round; i++) progress.AdvanceRound();
        }

        // SfxManager.PlaySfx reports every one-shot here.
        public static void OnSfx(AudioClip clip, float volume)
        {
            if (instance == null || !instance.capturing || clip == null) return;
            instance.LogSfx(clip, volume);
        }

        internal TrailerConfig cfg;
        ElevatorMatch match;
        internal ElevatorManager carA, carB;
        internal Transform world;
        bool capturing, finished;
        int frame, targetFrames, finishedAtFrame = -1, fromFrame, toFrame, encodedFrames;
        readonly List<Rig> rigs = new List<Rig>();
        readonly Dictionary<Camera, Rig> rigByCamera = new Dictionary<Camera, Rig>();
        MethodInfo fitBackdrop;
        FieldInfo phaseField;
        readonly StringBuilder log = new StringBuilder();
        readonly StringBuilder events = new StringBuilder();
        readonly StringBuilder sfx = new StringBuilder();
        readonly HashSet<AudioClip> savedClips = new HashSet<AudioClip>();
        readonly Dictionary<AudioClip, string> clipFiles = new Dictionary<AudioClip, string>();
        int lastCollisions, lastLoadA, lastLoadB, lastHappyA, lastHappyB, lastPointsA, lastPointsB;
        float shakeA, shakeB;
        readonly List<Renderer> hidden = new List<Renderer>();
        TextMesh[] textMeshes = Array.Empty<TextMesh>();
        PassengerSpeechBubble[] bubbles = Array.Empty<PassengerSpeechBubble>();
        int textScanFrame = -100;
        float startRealtime;
        bool InWindow => frame >= fromFrame && frame < toFrame;

        void Awake()
        {
            cfg = TrailerHooks.Config;
            fitBackdrop = typeof(ElevatorManager).GetMethod("FitAuthoredBackdrop", Any);
            phaseField = typeof(ElevatorManager).GetField("phase", Any);
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            RenderPipelineManager.endCameraRendering += AfterCamera;
            Debug.Log("[Trailer] armed: " + cfg.take + " world " + cfg.world + " round " + cfg.round);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.endCameraRendering -= AfterCamera;
        }

        void LateUpdate()
        {
            if (finished) return;
            if (cfg.startOn == "boot")
            {
                // Title / menu takes: no match needed, record from the first frame.
                if (!capturing) BeginCapture();
                LogBootFrame();
                return;
            }
            if (match == null || !match.enabled)
            {
                match = FindAnyObjectByType<ElevatorMatch>();
                if (match == null || !match.enabled) return;
            }
            carA = match.player;
            carB = match.Rival;
            if (carA == null || carB == null || carA.sceneView == null || carA.sceneView.exteriorCar == null) return;
            world = carA.sceneView.exteriorCar.parent;
            if (!capturing)
            {
                if (cfg.startOn == "match")
                {
                    if (!match.Running) return;
                }
                else
                {
                    if (!match.Running || match.DimensionRevealActive
                        || MenuManager.RoundPassengerIntroductionActive) return;
                    if (!carA.CountdownPlaying && !carA.Traveling && !carA.AtStop) return;
                }
                BeginCapture();
            }
            TrackEvents();
            float dt = Time.deltaTime;
            bool record = InWindow;
            foreach (Rig rig in rigs)
            {
                rig.UpdatePose(dt);
                rig.Cam.enabled = record;
            }
            LogFrame();
        }

        void BeginCapture()
        {
            capturing = true;
            startRealtime = Time.realtimeSinceStartup;
            targetFrames = Mathf.CeilToInt(cfg.captureSeconds * cfg.fps);
            fromFrame = Mathf.Max(0, Mathf.RoundToInt(cfg.recordFrom * cfg.fps));
            toFrame = cfg.recordTo > 0f ? Mathf.RoundToInt(cfg.recordTo * cfg.fps) : int.MaxValue;
            if (cfg.screen)
            {
                screenGrab = new ScreenGrab();
                screenGrab.Setup(this);
                Debug.Log("[Trailer] screen " + Screen.width + "x" + Screen.height);
            }
            foreach (string name in cfg.screen ? Array.Empty<string>() : cfg.rigs)
            {
                Rig rig = CreateRig(name);
                if (rig == null)
                {
                    Debug.LogWarning("[Trailer] unknown rig " + name);
                    continue;
                }
                rig.Setup(this, name);
                rigs.Add(rig);
                rigByCamera[rig.Cam] = rig;
            }
            if (match != null && carA != null && carB != null)
            {
                lastCollisions = match.CollisionCount;
                lastLoadA = carA.PassengerLoad; lastLoadB = carB.PassengerLoad;
                lastHappyA = carA.HappyDeliveries; lastHappyB = carB.HappyDeliveries;
                lastPointsA = carA.Points; lastPointsB = carB.Points;
            }
            Directory.CreateDirectory(Path.Combine(cfg.outDir, "sfx"));
            log.AppendLine("frame,left,collisions,timescale,"
                + "ax,ay,avel,afloor,aload,apoints,ahappy,aphase,aboost,"
                + "bx,by,bvel,bfloor,bload,bpoints,bhappy,bphase,bboost");
            events.AppendLine("frame,event,detail");
            sfx.AppendLine("frame,clip,volume,file");
            StartCoroutine(CaptureLoop());
            Debug.Log("[Trailer] capture started");
        }

        Rig CreateRig(string name)
        {
            switch (name)
            {
                case "game": return new GameRig();
                case "chaseA": return new ChaseRig(false);
                case "chaseB": return new ChaseRig(true);
                case "rideA": return new RideRig(false);
                case "rideB": return new RideRig(true);
                case "lowA": return new LowRig(false);
                case "lowB": return new LowRig(true);
                case "cabinA": return new CabinRig(false);
                case "cabinB": return new CabinRig(true);
                case "wide": return new WideRig();
                case "orbitA": return new OrbitRig(false);
                case "orbitB": return new OrbitRig(true);
                case "flyby": return new FlybyRig(TrailerHooks.Config.flybyRival);
                case "crane": return new CraneRig();
                default: return null;
            }
        }

        IEnumerator CaptureLoop()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                if (InWindow && screenGrab != null) screenGrab.Grab();
                if (InWindow)
                {
                    foreach (Rig rig in rigs) rig.Request();
                    AsyncGPUReadback.WaitAllRequests();
                    foreach (Rig rig in rigs) rig.Write();
                    encodedFrames++;
                }
                frame++;
                ApplySpeed();
                if (finishedAtFrame < 0 && match != null && match.Finished) finishedAtFrame = frame;
                if (frame % 600 == 0)
                    Debug.Log(string.Format(Inv, "[Trailer] {0}: frame {1}/{2}, {3:F0}s real",
                        cfg.take, frame, targetFrames, Time.realtimeSinceStartup - startRealtime));
                bool done = frame >= targetFrames || frame >= toFrame
                    || finishedAtFrame >= 0 && frame - finishedAtFrame >= cfg.postRollSeconds * cfg.fps;
                if (!done) continue;
                Finish();
                yield break;
            }
        }

        bool speedOverride;

        // Speed for the next frame from the config's ramp keys.
        void ApplySpeed()
        {
            int[] keys = cfg.speedFrames;
            float[] values = cfg.speedValues;
            if (keys == null || values == null || keys.Length == 0 || keys.Length != values.Length) return;
            float speed = 1f;
            if (frame >= keys[0] && frame <= keys[keys.Length - 1])
            {
                for (int i = 0; i < keys.Length - 1; i++)
                {
                    if (frame < keys[i] || frame > keys[i + 1]) continue;
                    float span = Mathf.Max(1, keys[i + 1] - keys[i]);
                    speed = Mathf.Lerp(values[i], values[i + 1], (frame - keys[i]) / span);
                    break;
                }
            }
            if (Mathf.Abs(speed - 1f) > .001f)
            {
                Time.timeScale = speed;
                TrailerTime.Scale = speed;
                speedOverride = true;
            }
            else if (speedOverride)
            {
                Time.timeScale = 1f;
                TrailerTime.Scale = 1f;
                speedOverride = false;
            }
        }

        void Finish()
        {
            finished = true;
            capturing = false;
            foreach (Rig rig in rigs) rig.Close();
            screenGrab?.Close();
            File.WriteAllText(Path.Combine(cfg.outDir, cfg.take + "_log.csv"), log.ToString());
            File.WriteAllText(Path.Combine(cfg.outDir, cfg.take + "_events.csv"), events.ToString());
            File.WriteAllText(Path.Combine(cfg.outDir, cfg.take + "_sfx.csv"), sfx.ToString());
            File.WriteAllText(Path.Combine(cfg.outDir, cfg.take + "_done.txt"), string.Format(Inv,
                "frames {0}\nencoded {1}\nfirstEncodedFrame {2}\nfps {3}\nreal {4:F1}s\nroundFinishedFrame {5}\n",
                frame, encodedFrames, fromFrame, cfg.fps, Time.realtimeSinceStartup - startRealtime, finishedAtFrame));
            Debug.Log("[Trailer] finished " + cfg.take);
            if (cfg.quitWhenDone) Application.Quit();
        }

        ScreenGrab screenGrab;
        void LogBootFrame() => log.Append(frame).Append('\n');

        // Records the finished window, HUD and menus included.
        sealed class ScreenGrab
        {
            RenderTexture rt;
            Process encoder;
            Stream pipe;
            byte[] bytes;
            int w, h;

            public void Setup(TrailerDirector d)
            {
                TrailerConfig c = d.cfg;
                w = Screen.width; h = Screen.height;
                rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.Create();
                bytes = new byte[w * h * 4];
                string path = Path.Combine(c.outDir, c.take + "_screen.mp4");
                string args = string.Format(Inv,
                    "-hide_banner -loglevel error -y -f rawvideo -pix_fmt rgba -s {0}x{1} -r {2} -i - "
                    + "-vf \"{5}scale={3}:{4}:flags=lanczos\" -c:v h264_videotoolbox -q:v {6} -pix_fmt yuv420p "
                    + "-movflags +faststart \"{7}\"",
                    w, h, c.fps, c.width, c.height, c.screenFlip ? "vflip," : "", c.quality, path);
                encoder = Process.Start(new ProcessStartInfo(c.ffmpeg, args)
                {
                    UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true
                });
                pipe = encoder.StandardInput.BaseStream;
            }

            public void Grab()
            {
                if (Screen.width != w || Screen.height != h) Debug.LogWarning("[Trailer] screen size changed");
                ScreenCapture.CaptureScreenshotIntoRenderTexture(rt);
                var request = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
                request.WaitForCompletion();
                if (!request.hasError) request.GetData<byte>().CopyTo(bytes);
                pipe.Write(bytes, 0, bytes.Length);
            }

            public void Close()
            {
                try { pipe.Flush(); pipe.Close(); encoder.WaitForExit(300000); }
                catch (Exception e) { Debug.LogException(e); }
                rt.Release();
            }
        }

        // ---------- Events, sound log and per-frame log ----------
        void TrackEvents()
        {
            int collisions = match.CollisionCount;
            if (collisions > lastCollisions)
            {
                shakeA = shakeB = 1f;
                Mark("collision", collisions.ToString(Inv));
                recentCollisions.Enqueue(frame);
            }
            lastCollisions = collisions;
            BreakDeadlock();
            TrackCar(carA, "A", ref lastLoadA, ref lastHappyA, ref lastPointsA);
            TrackCar(carB, "B", ref lastLoadB, ref lastHappyB, ref lastPointsB);
            TrackHazards();
            float udt = CrazyElevator.Trailer.TrailerTime.UnscaledDeltaTime;
            shakeA = Mathf.MoveTowards(shakeA, 0f, udt * 2.4f);
            shakeB = Mathf.MoveTowards(shakeB, 0f, udt * 2.4f);
        }

        // Shaft hazards and world events are scene objects that switch on and off.
        readonly Dictionary<string, bool> hazardState = new Dictionary<string, bool>();

        void TrackHazards()
        {
            ElevatorScene view = carA.sceneView;
            Hazard("tornado", view.tornado);
            Hazard("monster", view.monster);
            Hazard("security", view.securitySweep);
            Hazard("syrup", view.syrupSurge);
            Hazard("current", view.oceanCurrent);
            Hazard("vines", view.forestVineSweep);
            Hazard("gravity", view.spaceGravitySweep);
        }

        void Hazard(string name, GameObject target)
        {
            bool on = target != null && target.activeInHierarchy;
            hazardState.TryGetValue(name, out bool was);
            if (on != was) Mark(on ? "hazardOn" : "hazardOff", name);
            hazardState[name] = on;
        }

        // Two CPUs can pin each other and bump forever. When that happens, send
        // one of them to the far end of the world for a few seconds.
        readonly Queue<int> recentCollisions = new Queue<int>();
        int divertUntil = -1, diverts;

        void BreakDeadlock()
        {
            while (recentCollisions.Count > 0 && frame - recentCollisions.Peek() > 4 * cfg.fps)
                recentCollisions.Dequeue();
            if (recentCollisions.Count < 5 || frame < divertUntil) return;
            ElevatorManager car = diverts % 2 == 0 ? carB : carA;
            diverts++;
            recentCollisions.Clear();
            divertUntil = frame + 3 * cfg.fps;
            float floor = car.CurrentFloor;
            int min = car.ActiveMinFloor, max = car.ActiveMaxFloor;
            int target = floor - min < max - floor ? max : min;
            System.Type type = typeof(ElevatorManager);
            type.GetField("npcTargetFloor", Any)?.SetValue(car, target);
            type.GetField("npcTargetStop", Any)?.SetValue(car, ElevatorRound.CenterStop);
            type.GetField("npcTargetLaneX", Any)?.SetValue(car, float.NaN);
            type.GetField("npcReplanClock", Any)?.SetValue(car, 3f);
            type.GetField("travelDirection", Any)?.SetValue(car, target > floor ? 1 : -1);
            Mark("divert" + (car == carA ? "A" : "B"), target.ToString(Inv));
        }

        void TrackCar(ElevatorManager car, string id, ref int load, ref int happy, ref int points)
        {
            if (car.PassengerLoad > load) Mark("board" + id, car.PassengerLoad.ToString(Inv));
            if (car.PassengerLoad < load) Mark("drop" + id, car.PassengerLoad.ToString(Inv));
            if (car.HappyDeliveries > happy) Mark("happy" + id, car.HappyDeliveries.ToString(Inv));
            if (car.Points != points) Mark("points" + id, (car.Points - points).ToString(Inv));
            load = car.PassengerLoad;
            happy = car.HappyDeliveries;
            points = car.Points;
        }

        void Mark(string name, string detail) => events.Append(frame).Append(',').Append(name)
            .Append(',').Append(detail).Append('\n');

        void LogSfx(AudioClip clip, float volume)
        {
            if (!clipFiles.TryGetValue(clip, out string file))
            {
                file = SaveClip(clip);
                clipFiles[clip] = file;
            }
            sfx.Append(frame).Append(',').Append(clip.name.Replace(',', ' ')).Append(',')
                .Append(volume.ToString("F3", Inv)).Append(',').Append(file).Append('\n');
        }

        string SaveClip(AudioClip clip)
        {
            string safe = clip.name;
            foreach (char bad in Path.GetInvalidFileNameChars()) safe = safe.Replace(bad, '_');
            safe = safe.Replace(' ', '_').Replace(',', '_');
            string file = "sfx/" + safe + ".wav";
            try
            {
                var data = new float[clip.samples * clip.channels];
                if (!clip.GetData(data, 0)) return "";
                using var stream = new FileStream(Path.Combine(cfg.outDir, file), FileMode.Create);
                using var writer = new BinaryWriter(stream);
                long bytes = data.Length * 4L;
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write((int)(36 + bytes));
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)3);
                writer.Write((short)clip.channels);
                writer.Write(clip.frequency);
                writer.Write(clip.frequency * clip.channels * 4);
                writer.Write((short)(clip.channels * 4));
                writer.Write((short)32);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write((int)bytes);
                foreach (float sample in data) writer.Write(sample);
                return file;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Trailer] could not save clip " + clip.name + ": " + e.Message);
                return "";
            }
        }

        void LogFrame()
        {
            log.Append(frame).Append(',')
                .Append(carA.SecondsLeft.ToString("F2", Inv)).Append(',')
                .Append(match.CollisionCount).Append(',')
                .Append(Time.timeScale.ToString("F2", Inv)).Append(',');
            AppendCar(carA);
            log.Append(',');
            AppendCar(carB);
            log.Append('\n');
        }

        void AppendCar(ElevatorManager car)
        {
            Vector3 p = world.InverseTransformPoint(car.sceneView.exteriorCar.position);
            log.Append(p.x.ToString("F2", Inv)).Append(',').Append(p.y.ToString("F2", Inv)).Append(',')
                .Append(car.TravelVelocity.ToString("F2", Inv)).Append(',')
                .Append(car.CurrentFloor.ToString("F2", Inv)).Append(',')
                .Append(car.PassengerLoad).Append(',').Append(car.Points).Append(',')
                .Append(car.HappyDeliveries).Append(',')
                .Append(phaseField != null ? phaseField.GetValue(car) : "?").Append(',')
                .Append(car.BoostActive ? 1 : 0);
        }

        internal Vector3 Shake(bool rival)
        {
            float s = rival ? shakeB : shakeA;
            if (s <= 0f) return Vector3.zero;
            float t = CrazyElevator.Trailer.TrailerTime.UnscaledTime * 34f;
            return new Vector3(Mathf.PerlinNoise(t, .31f) - .5f, Mathf.PerlinNoise(.77f, t) - .5f, 0f)
                * (s * s * 2.2f);
        }

        // ---------- Per-camera fixes: backdrop fit and no text ----------
        void BeforeCamera(ScriptableRenderContext context, Camera cam)
        {
            if (!capturing || !rigByCamera.TryGetValue(cam, out Rig rig)) return;
            if (rig.FitsBackdrop && fitBackdrop != null && world != null)
            {
                try { fitBackdrop.Invoke(carA, new object[] { world, cam }); }
                catch (Exception e) { Debug.LogException(e); fitBackdrop = null; }
            }
            if (cfg.hideText) HideText();
        }

        void AfterCamera(ScriptableRenderContext context, Camera cam)
        {
            if (!rigByCamera.ContainsKey(cam)) return;
            foreach (Renderer r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
        }

        void HideText()
        {
            if (Time.frameCount - textScanFrame > 10)
            {
                textMeshes = FindObjectsByType<TextMesh>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                bubbles = FindObjectsByType<PassengerSpeechBubble>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                textScanFrame = Time.frameCount;
            }
            foreach (TextMesh text in textMeshes)
            {
                if (text == null) continue;
                var r = text.GetComponent<MeshRenderer>();
                if (r != null && r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            // The cabin's seven-segment floor counter is built from cubes, not text components.
            HideRenderersUnder(carA, ledField);
            HideRenderersUnder(carB, ledField);
            foreach (PassengerSpeechBubble bubble in bubbles)
            {
                if (bubble == null) continue;
                TextMesh label = bubble.GetComponentInChildren<TextMesh>(false);
                if (label == null || !label.gameObject.activeInHierarchy) continue;
                foreach (Renderer r in bubble.GetComponentsInChildren<Renderer>(false))
                    if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
        }

        static readonly FieldInfo ledField = typeof(ElevatorManager).GetField("floorLedDigits", Any);

        void HideRenderersUnder(ElevatorManager car, FieldInfo field)
        {
            if (car == null || field == null) return;
            if (!(field.GetValue(car) is Transform root) || root == null) return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(false))
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
        }

        // ---------- Camera rigs ----------
        internal Vector3 CarLocal(ElevatorManager car)
            => world.InverseTransformPoint(car.sceneView.exteriorCar.position);

        abstract class Rig
        {
            public Camera Cam;
            public RenderTexture Rt;
            public string Name;
            public virtual bool FitsBackdrop => true;
            protected TrailerDirector D;
            Process encoder;
            Stream pipe;
            byte[] bytes;
            AsyncGPUReadbackRequest request;
            bool hasFrame;

            protected abstract Camera Source { get; }
            public abstract void UpdatePose(float dt);

            public void Setup(TrailerDirector director, string name)
            {
                D = director;
                Name = name;
                TrailerConfig c = D.cfg;
                var desc = new RenderTextureDescriptor(c.width, c.height, GraphicsFormat.R8G8B8A8_SRGB,
                    SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil)) { msaaSamples = 1 };
                Rt = new RenderTexture(desc) { name = "Trailer " + name };
                Rt.Create();
                var go = new GameObject("Trailer camera " + name);
                DontDestroyOnLoad(go);
                Cam = go.AddComponent<Camera>();
                Camera source = Source;
                if (source != null) Cam.CopyFrom(source);
                Cam.targetTexture = Rt;
                Cam.rect = new Rect(0f, 0f, 1f, 1f);
                Cam.depth = -50f;
                Cam.enabled = true;
                Cam.aspect = (float)c.width / c.height;
                var data = Cam.GetUniversalAdditionalCameraData();
                UniversalAdditionalCameraData from = source != null ? source.GetUniversalAdditionalCameraData() : null;
                data.renderType = CameraRenderType.Base;
                if (from != null)
                {
                    data.renderPostProcessing = from.renderPostProcessing;
                    data.renderShadows = from.renderShadows;
                    data.volumeLayerMask = from.volumeLayerMask;
                    data.stopNaN = from.stopNaN;
                    data.dithering = from.dithering;
                    data.antialiasing = from.antialiasing;
                    data.antialiasingQuality = from.antialiasingQuality;
                }
                if (data.antialiasing == AntialiasingMode.None)
                {
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    data.antialiasingQuality = AntialiasingQuality.High;
                }
                bytes = new byte[c.width * c.height * 4];
                string path = Path.Combine(c.outDir, c.take + "_" + name + ".mp4");
                string args = string.Format(Inv,
                    "-hide_banner -loglevel error -y -f rawvideo -pix_fmt rgba -s {0}x{1} -r {2} -i - "
                    + "-vf vflip -c:v h264_videotoolbox -q:v {3} -pix_fmt yuv420p -movflags +faststart \"{4}\"",
                    c.width, c.height, c.fps, c.quality, path);
                encoder = Process.Start(new ProcessStartInfo(c.ffmpeg, args)
                {
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    CreateNoWindow = true
                });
                pipe = encoder.StandardInput.BaseStream;
                UpdatePose(0f);
            }

            protected void CopyLook(Camera src, bool pose)
            {
                if (src == null) return;
                if (pose) Cam.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
                Cam.backgroundColor = src.backgroundColor;
                Cam.clearFlags = src.clearFlags;
                Cam.cullingMask = src.cullingMask;
                Cam.nearClipPlane = pose ? src.nearClipPlane : Mathf.Min(src.nearClipPlane, .3f);
                Cam.farClipPlane = Mathf.Max(src.farClipPlane, pose ? 0f : 400f);
            }

            public void Request() => request = AsyncGPUReadback.Request(Rt, 0, TextureFormat.RGBA32);

            public void Write()
            {
                if (!request.hasError)
                {
                    request.GetData<byte>().CopyTo(bytes);
                    hasFrame = true;
                }
                else Debug.LogWarning("[Trailer] readback failed on " + Name);
                if (hasFrame) pipe.Write(bytes, 0, bytes.Length);
            }

            public void Close()
            {
                try
                {
                    pipe.Flush();
                    pipe.Close();
                    encoder.WaitForExit(300000);
                }
                catch (Exception e) { Debug.LogException(e); }
                Cam.targetTexture = null;
                Rt.Release();
            }
        }

        // Follows one car's position and velocity, in the shaft's local space.
        abstract class CarRig : Rig
        {
            protected readonly bool Rival;
            protected CarRig(bool rival) { Rival = rival; }
            protected ElevatorManager Car => Rival ? D.carB : D.carA;
            protected override Camera Source => D.carA.ShaftCamera;
            protected Vector3 Velocity;
            protected bool Cut;
            Vector3 last;
            bool seen;

            // Returns the car centre; Cut is true on the first frame and after a warp.
            protected Vector3 Track(float dt, float lift)
            {
                Vector3 car = D.CarLocal(Car) + new Vector3(0f, lift, 0f);
                Cut = !seen;
                Vector3 raw = dt > 0f && seen ? (car - last) / dt : Velocity;
                if (seen && raw.magnitude > 260f) { Cut = true; raw = Vector3.zero; }
                last = car;
                seen = true;
                if (Cut) Velocity = Vector3.zero;
                else if (dt > 0f) Velocity = Vector3.Lerp(Velocity, raw, 1f - Mathf.Exp(-7f * dt));
                return car;
            }

            protected void Place(Vector3 cameraLocal, Vector3 lookLocal, float roll, float fov)
            {
                Transform w = D.world;
                Vector3 position = w.TransformPoint(cameraLocal);
                Vector3 target = w.TransformPoint(lookLocal);
                Cam.transform.SetPositionAndRotation(position,
                    Quaternion.LookRotation(target - position, w.up) * Quaternion.Euler(0f, 0f, roll));
                Cam.fieldOfView = fov;
                CopyLook(D.carA.ShaftCamera, false);
            }
        }

        // Exactly what the player sees, minus the HUD.
        sealed class GameRig : Rig
        {
            protected override Camera Source => D.carA.ShaftCamera;
            public override void UpdatePose(float dt)
            {
                Camera src = D.carA.ShaftCamera;
                CopyLook(src, true);
                if (src == null) return;
                Cam.fieldOfView = src.fieldOfView;
                Cam.orthographic = src.orthographic;
            }
        }

        // The car's own interior camera (top-down into the cabin).
        sealed class CabinRig : Rig
        {
            readonly bool rival;
            public CabinRig(bool rival) { this.rival = rival; }
            ElevatorManager Car => rival ? D.carB : D.carA;
            public override bool FitsBackdrop => false;
            protected override Camera Source => Car.CabinCamera;
            public override void UpdatePose(float dt)
            {
                Camera src = Car.CabinCamera;
                CopyLook(src, true);
                if (src != null) Cam.fieldOfView = src.fieldOfView;
            }
        }

        // A long-lens follow camera that lags the car a little, so speed reads on screen.
        sealed class ChaseRig : CarRig
        {
            public ChaseRig(bool rival) : base(rival) { }
            Vector3 cam, camVelocity, look, lookVelocity;
            float roll, rollVelocity;

            public override void UpdatePose(float dt)
            {
                TrailerConfig c = D.cfg;
                Vector3 car = Track(dt, 2.4f);
                float climb = Mathf.Clamp(Velocity.y / 34f, -1f, 1f);
                float side = Rival ? -c.chaseSide : c.chaseSide;
                Vector3 want = car + new Vector3(side - Velocity.x * .08f, c.chaseHeight - climb * 4f, -c.chaseDistance);
                Vector3 aim = car + new Vector3(Velocity.x * .12f, Velocity.y * .1f, 0f);
                if (Cut) { cam = want; look = aim; camVelocity = lookVelocity = Vector3.zero; roll = 0f; }
                else if (dt > 0f)
                {
                    cam = Vector3.SmoothDamp(cam, want, ref camVelocity, .13f, Mathf.Infinity, dt);
                    look = Vector3.SmoothDamp(look, aim, ref lookVelocity, .07f, Mathf.Infinity, dt);
                    roll = Mathf.SmoothDamp(roll, Mathf.Clamp(-Velocity.x * .28f, -7f, 7f), ref rollVelocity,
                        .3f, Mathf.Infinity, dt);
                }
                Place(cam + D.Shake(Rival), look, roll,
                    c.chaseFov + Mathf.Clamp(Velocity.magnitude * .1f, 0f, 7f));
            }
        }

        // Close, eye-level, three-quarter view: riders in the glass car and on the landing.
        sealed class RideRig : CarRig
        {
            public RideRig(bool rival) : base(rival) { }
            Vector3 cam, camVelocity, look, lookVelocity;

            public override void UpdatePose(float dt)
            {
                TrailerConfig c = D.cfg;
                Vector3 car = Track(dt, 1.9f);
                float side = Rival ? -c.rideSide : c.rideSide;
                Vector3 want = car + new Vector3(side, c.rideHeight, -c.rideDistance);
                Vector3 aim = car + new Vector3(Velocity.x * .05f, Velocity.y * .05f, 0f);
                if (Cut) { cam = want; look = aim; camVelocity = lookVelocity = Vector3.zero; }
                else if (dt > 0f)
                {
                    cam = Vector3.SmoothDamp(cam, want, ref camVelocity, .08f, Mathf.Infinity, dt);
                    look = Vector3.SmoothDamp(look, aim, ref lookVelocity, .05f, Mathf.Infinity, dt);
                }
                Place(cam + D.Shake(Rival) * .6f, look, 0f, c.rideFov);
            }
        }

        // Wide-angle camera under (or over) the car: it rockets past the lens.
        sealed class LowRig : CarRig
        {
            public LowRig(bool rival) : base(rival) { }
            Vector3 cam, camVelocity, look, lookVelocity;
            float lean = 1f, leanVelocity;

            public override void UpdatePose(float dt)
            {
                TrailerConfig c = D.cfg;
                Vector3 car = Track(dt, 2.2f);
                float wantLean = Velocity.y < -3f ? -1f : Velocity.y > 3f ? 1f : lean;
                if (dt > 0f) lean = Mathf.SmoothDamp(lean, wantLean, ref leanVelocity, .35f, Mathf.Infinity, dt);
                float side = Rival ? 3f : -3f;
                Vector3 want = car + new Vector3(side, -c.lowHeight * lean, -c.lowDistance);
                Vector3 aim = car + new Vector3(0f, Velocity.y * .04f, 0f);
                if (Cut) { cam = want; look = aim; camVelocity = lookVelocity = Vector3.zero; }
                else if (dt > 0f)
                {
                    cam = Vector3.SmoothDamp(cam, want, ref camVelocity, .22f, Mathf.Infinity, dt);
                    look = Vector3.SmoothDamp(look, aim, ref lookVelocity, .05f, Mathf.Infinity, dt);
                }
                Place(cam + D.Shake(Rival), look, Mathf.Clamp(-Velocity.x * .4f, -10f, 10f), c.lowFov);
            }
        }

        // A slow telephoto shot that keeps both cars in frame.
        sealed class WideRig : Rig
        {
            protected override Camera Source => D.carA.ShaftCamera;
            Vector3 centre, centreVelocity;
            float half, halfVelocity, clock;
            bool ready;

            public override void UpdatePose(float dt)
            {
                TrailerConfig c = D.cfg;
                clock += dt;
                Vector3 a = D.CarLocal(D.carA) + Vector3.up * 2.4f;
                Vector3 b = D.CarLocal(D.carB) + Vector3.up * 2.4f;
                Vector3 mid = (a + b) * .5f;
                float aspect = (float)c.width / c.height;
                float wantHalf = Mathf.Max(Mathf.Abs(a.y - b.y) * .5f + 7f, Mathf.Abs(a.x - b.x) * .5f / aspect + 7f);
                wantHalf = Mathf.Clamp(wantHalf, 11f, 44f);
                if (!ready) { centre = mid; half = wantHalf; ready = true; }
                else if (dt > 0f)
                {
                    centre = Vector3.SmoothDamp(centre, mid, ref centreVelocity, .45f, Mathf.Infinity, dt);
                    half = Mathf.SmoothDamp(half, wantHalf, ref halfVelocity, .7f, Mathf.Infinity, dt);
                }
                float fov = c.wideFov;
                float distance = half / Mathf.Tan(fov * .5f * Mathf.Deg2Rad);
                Vector3 drift = new Vector3(Mathf.Sin(clock * .21f) * 5f, 2.5f + Mathf.Sin(clock * .13f) * 1.5f, 0f);
                Vector3 cam = centre + drift + new Vector3(0f, 0f, -distance);
                Transform w = D.world;
                Vector3 position = w.TransformPoint(cam);
                Cam.transform.SetPositionAndRotation(position,
                    Quaternion.LookRotation(w.TransformPoint(centre) - position, w.up));
                Cam.fieldOfView = fov;
                CopyLook(D.carA.ShaftCamera, false);
                Cam.farClipPlane = Mathf.Max(Cam.farClipPlane, distance + 200f);
            }
        }

        // World reveal: starts high over the top floor and cranes down to the two
        // cars at the start line, then stays on them as a close two-shot.
        sealed class CraneRig : Rig
        {
            protected override Camera Source => D.carA.ShaftCamera;
            float clock;
            Vector3 centre, centreVelocity;
            bool ready;

            public override void UpdatePose(float dt)
            {
                TrailerConfig c = D.cfg;
                clock += dt;
                Vector3 a = D.CarLocal(D.carA) + Vector3.up * 2.4f;
                Vector3 b = D.CarLocal(D.carB) + Vector3.up * 2.4f;
                Vector3 mid = (a + b) * .5f;
                if (!ready) { centre = mid; ready = true; }
                else if (dt > 0f) centre = Vector3.SmoothDamp(centre, mid, ref centreVelocity, .35f, Mathf.Infinity, dt);
                float floorHeight = ElevatorManager.ShaftFloorHeight;
                float top = (D.carA.ActiveMaxFloor + 1) * floorHeight;
                float bottom = D.carA.ActiveMinFloor * floorHeight;
                Vector3 highLook = new Vector3(ElevatorMatch.ShaftCenterX, (top + bottom) * .5f + 6f, 0f);
                float spread = Mathf.Abs(a.x - b.x) * .5f;
                Vector3 low = centre + new Vector3(0f, 3.5f, -(20f + spread * 1.2f));
                float u = Mathf.Clamp01(clock / Mathf.Max(.1f, c.craneSeconds));
                float e = u * u * (3f - 2f * u);
                e = e * e * (3f - 2f * e);
                // Swing around the tower on the way down: yaw fades to zero as the crane lands.
                Quaternion swing = Quaternion.Euler(0f, c.craneYaw * (1f - e), 0f);
                Vector3 high = highLook + swing * new Vector3(0f, top + c.craneHeight - highLook.y, -58f);
                Vector3 cam = Vector3.Lerp(high, low, e);
                Vector3 look = Vector3.Lerp(highLook, centre, e);
                Transform w = D.world;
                Vector3 position = w.TransformPoint(cam);
                Cam.transform.SetPositionAndRotation(position,
                    Quaternion.LookRotation(w.TransformPoint(look) - position, w.up));
                Cam.fieldOfView = Mathf.Lerp(50f, 38f, e);
                CopyLook(D.carA.ShaftCamera, false);
            }
        }

        // A fixed camera that pans after a car as it rushes past the lens.
        sealed class FlybyRig : CarRig
        {
            public FlybyRig(bool rival) : base(rival) { }
            Vector3 look, lookVelocity;

            public override void UpdatePose(float dt)
            {
                TrailerConfig c = D.cfg;
                Vector3 car = Track(dt, 2.2f);
                float[] p = c.flybyPos != null && c.flybyPos.Length == 3 ? c.flybyPos : new[] { 0f, 20f, -16f };
                Vector3 position = new Vector3(p[0], p[1], p[2]);
                if (Cut) { look = car; lookVelocity = Vector3.zero; }
                else if (dt > 0f) look = Vector3.SmoothDamp(look, car, ref lookVelocity, .12f, Mathf.Infinity, dt);
                Place(position + D.Shake(Rival) * .5f, look, 0f, c.flybyFov);
            }
        }

        // Circles a car to show that the cabin and the world have depth.
        sealed class OrbitRig : CarRig
        {
            public OrbitRig(bool rival) : base(rival) { }
            Vector3 centre, centreVelocity;
            float clock;

            public override void UpdatePose(float dt)
            {
                TrailerConfig c = D.cfg;
                clock += dt;
                Vector3 car = Track(dt, 2.4f);
                if (Cut) { centre = car; centreVelocity = Vector3.zero; }
                else if (dt > 0f) centre = Vector3.SmoothDamp(centre, car, ref centreVelocity, .2f, Mathf.Infinity, dt);
                float yaw = c.orbitYaw * Mathf.Sin(clock * .27f + (Rival ? 2f : 0f));
                Vector3 offset = Quaternion.Euler(c.orbitPitch, yaw, 0f) * new Vector3(0f, 0f, -c.orbitRadius);
                Place(centre + offset + D.Shake(Rival), centre, 0f, c.orbitFov);
            }
        }
    }
}
