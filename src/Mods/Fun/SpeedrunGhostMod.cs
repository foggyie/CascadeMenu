using System.Collections.Generic;
using System.Globalization;
using NonsenseMenu.Menu;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.UI;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Fun
{
    /// <summary>
    /// Speedrun Ghost: race against your own best run.
    ///
    /// Press the bind (controller button or F7) to start, press again to
    /// finish. Every run records your head and hands 30 times a second; your
    /// fastest run is kept and replayed as a glowing ghost gorilla (head orb,
    /// two hand orbs and a fading trail) every time you start a new attempt,
    /// so you can see exactly where you are ahead or behind. A HUD shows the
    /// running time, your best and the live difference. Purely local.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Fun")]
    public sealed class SpeedrunGhostMod : OverlayMod
    {
        private const float SampleRate = 30f;
        private const int MaxSamples = 30 * 60 * 5; // five minutes

        private struct Sample
        {
            public float T;
            public Vector3 Head, Left, Right;
        }

        private readonly VrBindSetting _bind;
        private readonly List<Sample> _current = new List<Sample>(2048);
        private List<Sample> _best;
        private float _bestTime = -1f;
        private bool _running;
        private float _startTime;
        private float _nextSample;
        private float _lastTime = -1f;
        private bool _showGhost = true;
        private bool _showTrail = true;

        private GameObject _ghostRoot;
        private Transform _ghostHead, _ghostLeft, _ghostRight;
        private LineRenderer _trail;
        private Material _ghostMat;

        public SpeedrunGhostMod()
        {
            Name = "Speedrun Ghost";
            DefaultAnchor = HudAnchor.TopCenter;
            DefaultSlot = 1;
            Design = HudDesign.GaugeWindow;
            AccentColor = new Color(1f, 0.78f, 0.25f, 1f);
            BadgeIcon = NonsenseIcon.Play;
            CardWidth = 330f;
            CardHeight = 110f;
            FontSize = 18f;
            RefreshInterval = 0.05f;

            _bind = new VrBindSetting(this, VrButton.LeftStick);
            _bind.AddTo(s => AddSetting(s), "Start / finish button");
            AddSetting(ModSetting.Toggle("ghost", "Show ghost", "Replay your best run as a glowing ghost",
                () => _showGhost, v => _showGhost = v));
            AddSetting(ModSetting.Toggle("trail", "Show ghost trail", "Draw the best run's path",
                () => _showTrail, v => _showTrail = v));
            AddSetting(ModSetting.Info("best", "Best time", "Fastest finished run this session",
                () => _bestTime < 0f ? "None yet" : Clock(_bestTime)));
        }

        protected override void OnOverlayStarted()
        {
            _running = false;
        }

        protected override void OnOverlayStopped()
        {
            _running = false;
            DestroyGhost();
        }

        public override void Update()
        {
            Keyboard kb = NonsenseMenu.Mods.Core.ModKit.Keys;
            bool key = kb != null && kb.f7Key.wasPressedThisFrame && !DesktopBlocked();
            if (_bind.Pressed() || key)
            {
                if (_running) Finish();
                else Begin();
            }

            if (_running && Time.time >= _nextSample && _current.Count < MaxSamples)
            {
                _nextSample = Time.time + 1f / SampleRate;
                _current.Add(Capture(Time.time - _startTime));
            }

            UpdateGhost();
        }

        private static bool DesktopBlocked()
        {
            NonsenseMenuBehaviour menu = NonsenseMenuBehaviour.Instance;
            return menu != null && (menu.IsTyping || menu.IsRebinding);
        }

        private void Begin()
        {
            _current.Clear();
            _running = true;
            _startTime = Time.time;
            _nextSample = 0f;
            ModKit.Notify("Speedrun Ghost", _best != null ? "Go! Race your ghost (" + Clock(_bestTime) + ")" : "Go! Recording your first run");
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(true, 0.4f, 0.1f);
        }

        private void Finish()
        {
            _running = false;
            float time = Time.time - _startTime;
            _current.Add(Capture(time));
            _lastTime = time;

            if (_bestTime < 0f || time < _bestTime)
            {
                float old = _bestTime;
                _bestTime = time;
                _best = new List<Sample>(_current);
                if (_trail != null) _trail.positionCount = 0; // rebuilt from the new best next run
                ModKit.Notify("New best!", Clock(time) + (old > 0f ? "  (" + Delta(time - old) + ")" : string.Empty));
            }
            else
            {
                ModKit.Notify("Run finished", Clock(time) + "  (" + Delta(time - _bestTime) + ")");
            }
            if (GorillaTagger.Instance != null) GorillaTagger.Instance.StartVibration(false, 0.5f, 0.15f);
        }

        private static Sample Capture(float t)
        {
            var sample = new Sample { T = t };
            GTPlayer player = GTPlayer.Instance;
            Transform head = ModKit.Head;
            sample.Head = head != null ? head.position : Vector3.zero;
            Transform left = null, right = null;
            if (player != null)
            {
                try { left = player.GetHandFollower(true); right = player.GetHandFollower(false); } catch { }
            }
            sample.Left = left != null ? left.position : sample.Head;
            sample.Right = right != null ? right.position : sample.Head;
            return sample;
        }

        // -----------------------------------------------------------------
        // Ghost replay
        // -----------------------------------------------------------------

        private void UpdateGhost()
        {
            bool show = _running && _best != null && _best.Count > 1 && _showGhost;
            if (!show)
            {
                if (_ghostRoot != null) _ghostRoot.SetActive(false);
                return;
            }

            EnsureGhost();
            _ghostRoot.SetActive(true);

            float t = Time.time - _startTime;
            Sample s = SampleAt(_best, t);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
            _ghostMat.color = new Color(1f, 0.82f, 0.3f, 0.55f * pulse);
            _ghostHead.position = s.Head;
            _ghostLeft.position = s.Left;
            _ghostRight.position = s.Right;

            if (_trail != null)
            {
                _trail.enabled = _showTrail;
                if (_showTrail && _trail.positionCount == 0)
                {
                    int step = Mathf.Max(1, _best.Count / 400);
                    var points = new List<Vector3>();
                    for (int i = 0; i < _best.Count; i += step) points.Add(_best[i].Head - Vector3.up * 0.25f);
                    _trail.positionCount = points.Count;
                    _trail.SetPositions(points.ToArray());
                }
            }
        }

        private static Sample SampleAt(List<Sample> run, float t)
        {
            if (t <= run[0].T) return run[0];
            Sample last = run[run.Count - 1];
            if (t >= last.T) return last;

            // Binary search for the bracketing samples.
            int lo = 0, hi = run.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (run[mid].T <= t) lo = mid; else hi = mid;
            }
            Sample a = run[lo], b = run[hi];
            float k = Mathf.InverseLerp(a.T, b.T, t);
            return new Sample
            {
                T = t,
                Head = Vector3.Lerp(a.Head, b.Head, k),
                Left = Vector3.Lerp(a.Left, b.Left, k),
                Right = Vector3.Lerp(a.Right, b.Right, k)
            };
        }

        private void EnsureGhost()
        {
            if (_ghostRoot != null) return;
            _ghostRoot = new GameObject("NonsenseSpeedrunGhost");
            if (Plugin.Root != null) _ghostRoot.transform.SetParent(Plugin.Root.transform, false);

            _ghostMat = ModKit.UnlitMaterial(new Color(1f, 0.82f, 0.3f, 0.55f), ModKit.SoftCircleTexture());
            _ghostMat.renderQueue = 3100;

            _ghostHead = Orb("Head", 0.28f);
            _ghostLeft = Orb("LeftHand", 0.12f);
            _ghostRight = Orb("RightHand", 0.12f);

            _trail = ModKit.Line("Trail", _ghostRoot.transform, 20, 0.02f);
            _trail.startColor = new Color(1f, 0.82f, 0.3f, 0.5f);
            _trail.endColor = new Color(1f, 0.5f, 0.2f, 0.15f);
            _trail.positionCount = 0;
        }

        private Transform Orb(string name, float size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_ghostRoot.transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = ModKit.SoftCircleSprite();
            renderer.sharedMaterial = _ghostMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<FaceCamera>();
            go.transform.localScale = Vector3.one * (size / 0.64f); // sprite is 64px at 100 ppu
            return go.transform;
        }

        private void DestroyGhost()
        {
            if (_ghostRoot != null) Object.Destroy(_ghostRoot);
            if (_ghostMat != null) Object.Destroy(_ghostMat);
            _ghostRoot = null;
            _ghostMat = null;
            _trail = null;
        }

        // -----------------------------------------------------------------
        // HUD
        // -----------------------------------------------------------------

        protected override string Build()
        {
            string button = VrInput.Name(_bind.Button);
            if (_running)
            {
                float t = Time.time - _startTime;
                GaugeValue = _bestTime > 0f ? Mathf.Clamp01(t / _bestTime) : -1f;
                string delta = string.Empty;
                if (_best != null)
                {
                    float diff = t - TimeAtSamePlace(t);
                    delta = "  " + (diff <= 0f ? "<color=#6CFF9E>" : "<color=#FF6B6B>") + Delta(diff) + "</color>";
                }
                return "<color=#FFC740><b>RUN</b></color>  <b>" + Clock(t) + "</b>" + delta + "\n" +
                       "<size=80%><color=#8E9BAE>Best " + (_bestTime > 0f ? Clock(_bestTime) : "--") +
                       " · finish: " + button + " / F7</color></size>";
            }

            GaugeValue = 0f;
            return "<color=#FFC740><b>SPEEDRUN</b></color>  " + (_lastTime > 0f ? "last " + Clock(_lastTime) : "ready") + "\n" +
                   "<size=80%><color=#8E9BAE>Best " + (_bestTime > 0f ? Clock(_bestTime) : "--") +
                   " · start: " + button + " / F7</color></size>";
        }

        /// <summary>When the ghost was closest to where you are now (for the live ahead/behind split).</summary>
        private float TimeAtSamePlace(float now)
        {
            Transform head = ModKit.Head;
            if (head == null || _best == null || _best.Count == 0) return now;
            Vector3 p = head.position;
            float bestDist = float.MaxValue, bestT = now;
            int step = Mathf.Max(1, _best.Count / 600);
            for (int i = 0; i < _best.Count; i += step)
            {
                float d = (_best[i].Head - p).sqrMagnitude;
                if (d < bestDist) { bestDist = d; bestT = _best[i].T; }
            }
            return bestT;
        }

        private static string Clock(float seconds)
        {
            int minutes = Mathf.FloorToInt(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return minutes.ToString("00") + ":" + rest.ToString("00.00", CultureInfo.InvariantCulture);
        }

        private static string Delta(float seconds)
        {
            return (seconds >= 0f ? "+" : "-") + Mathf.Abs(seconds).ToString("0.00", CultureInfo.InvariantCulture) + "s";
        }
    }

    /// <summary>Keeps a sprite facing the camera.</summary>
    internal sealed class FaceCamera : MonoBehaviour
    {
        private void LateUpdate()
        {
            Camera camera = ModKit.ViewCamera;
            if (camera == null) return;
            transform.rotation = Quaternion.LookRotation(transform.position - camera.transform.position, Vector3.up);
        }
    }
}
