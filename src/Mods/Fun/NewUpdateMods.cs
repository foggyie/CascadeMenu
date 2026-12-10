using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using CascadeMenu.Mods.Core;
using CascadeMenu.Mods.Snake;
using CascadeMenu.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace CascadeMenu.Mods.Fun
{
    // ---------------------------------------------------------------------
    // Mods built on systems added in the November 2026 Gorilla Tag update.
    // Everything here only changes what YOU see, except Catch Assist, which
    // uses the game's own new "catch a projectile" message and is therefore
    // covered by Modded Protection (Game category).
    // ---------------------------------------------------------------------

    /// <summary>
    /// Ghost Radar: finds the new wandering, lurker and chasing ghosts and
    /// marks each one through walls (diamond + beam), with a HUD that lists
    /// what is near you. Only changes your view.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Visual")]
    public sealed class GhostRadarOverlay : OverlayMod
    {
        private const int MaxMarkers = 12;
        private static readonly string[] TypeNames = { "WanderingGhost", "GorillaTagScripts.LurkerGhost", "HalloweenGhostChaser" };
        private static readonly string[] Labels = { "Wanderer", "Lurker", "Chaser" };
        private static readonly Color[] Colors =
        {
            new Color(0.55f, 0.95f, 1f, 1f), new Color(0.8f, 0.55f, 1f, 1f), new Color(1f, 0.45f, 0.35f, 1f)
        };

        private Type[] _types;
        private readonly List<KeyValuePair<Component, int>> _found = new List<KeyValuePair<Component, int>>();
        private float _nextScan;
        private bool _markers = true;
        private bool _alert = true;
        private readonly HashSet<int> _seen = new HashSet<int>();

        private GameObject _root;
        private Material _material;
        private readonly List<LineRenderer> _diamonds = new List<LineRenderer>();
        private readonly List<LineRenderer> _beams = new List<LineRenderer>();

        public GhostRadarOverlay()
        {
            Name = "Ghost Radar";
            DefaultAnchor = HudAnchor.TopRight;
            DefaultSlot = 6;
            Design = HudDesign.TerminalWindow;
            AccentColor = new Color(0.7f, 0.6f, 1f, 1f);
            BadgeIcon = CascadeIcon.Eye;
            CardWidth = 300f;
            CardHeight = 120f;
            FontSize = 16.5f;
            AutoSize = true;
            RefreshInterval = 0.25f;
            AddSetting(ModSetting.Toggle("markers", "Markers through walls", "Diamond and beam over every ghost",
                () => _markers, v => _markers = v));
            AddSetting(ModSetting.Toggle("alert", "Alert", "Toast when a new ghost shows up",
                () => _alert, v => _alert = v));
        }

        protected override void OnOverlayStarted()
        {
            _nextScan = 0f;
            _seen.Clear();
            if (_types == null)
            {
                _types = new Type[TypeNames.Length];
                Assembly game = typeof(GorillaTagger).Assembly;
                for (int i = 0; i < TypeNames.Length; i++) _types[i] = game.GetType(TypeNames[i], false);
            }
        }

        protected override void OnOverlayStopped()
        {
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _root = null;
            _material = null;
            _diamonds.Clear();
            _beams.Clear();
            _found.Clear();
        }

        public override void Update()
        {
            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + 2f;
                Scan();
            }
            DrawMarkers();
        }

        private void Scan()
        {
            _found.Clear();
            if (_types == null) return;
            for (int t = 0; t < _types.Length; t++)
            {
                if (_types[t] == null) continue;
                UnityEngine.Object[] all = UnityEngine.Object.FindObjectsByType(_types[t], FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    var component = all[i] as Component;
                    if (component == null || !component.gameObject.activeInHierarchy) continue;
                    _found.Add(new KeyValuePair<Component, int>(component, t));
                    if (_seen.Add(component.GetInstanceID()) && _alert)
                    {
                        ModKit.Notify("Ghost Radar", Labels[t] + " ghost spotted " + Mathf.RoundToInt(Distance(component)) + " m away");
                    }
                }
            }
            _found.Sort((a, b) => Distance(a.Key).CompareTo(Distance(b.Key)));
        }

        private static float Distance(Component c)
        {
            return c != null ? Vector3.Distance(ModKit.HeadPosition, c.transform.position) : float.MaxValue;
        }

        private void DrawMarkers()
        {
            int count = _markers ? Mathf.Min(_found.Count, MaxMarkers) : 0;
            if (count > 0) EnsureMarkers();
            Camera camera = ModKit.ViewCamera;
            Vector3 right = camera != null ? camera.transform.right : Vector3.right;

            for (int i = 0; i < _diamonds.Count; i++)
            {
                bool on = i < count && _found[i].Key != null;
                _diamonds[i].enabled = on;
                _beams[i].enabled = on;
                if (!on) continue;

                Vector3 p = _found[i].Key.transform.position;
                Color c = Colors[_found[i].Value];
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f + i);
                float size = 0.25f + 0.05f * pulse;
                Vector3 top = p + Vector3.up * 0.9f;
                _diamonds[i].SetPosition(0, top + Vector3.up * size);
                _diamonds[i].SetPosition(1, top + right * size);
                _diamonds[i].SetPosition(2, top - Vector3.up * size);
                _diamonds[i].SetPosition(3, top - right * size);
                _diamonds[i].SetPosition(4, top + Vector3.up * size);
                _beams[i].SetPosition(0, p);
                _beams[i].SetPosition(1, top - Vector3.up * size);
                c.a = 0.75f + 0.25f * pulse;
                _diamonds[i].startColor = _diamonds[i].endColor = c;
                c.a = 0.4f;
                _beams[i].startColor = _beams[i].endColor = c;
            }
        }

        private void EnsureMarkers()
        {
            if (_root == null)
            {
                _root = new GameObject("CascadeGhostRadar");
                if (Plugin.Root != null) _root.transform.SetParent(Plugin.Root.transform, false);
                Shader shader = Shader.Find("Hidden/Internal-Colored") ?? Shader.Find("Sprites/Default");
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 4100 };
                _material.SetInt("_ZTest", (int)CompareFunction.Always);
                _material.SetInt("_ZWrite", 0);
                _material.SetInt("_Cull", (int)CullMode.Off);
                _material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                _material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            }
            while (_diamonds.Count < MaxMarkers)
            {
                _diamonds.Add(MakeLine("Diamond", 5, 0.03f));
                _beams.Add(MakeLine("Beam", 2, 0.015f));
            }
        }

        private LineRenderer MakeLine(string name, int points, float width)
        {
            LineRenderer line = ModKit.Line(name, _root.transform, 40, width);
            if (line.sharedMaterial != null) UnityEngine.Object.Destroy(line.sharedMaterial);
            line.sharedMaterial = _material;
            line.positionCount = points;
            line.enabled = false;
            return line;
        }

        protected override string Build()
        {
            if (_types == null || (_types[0] == null && _types[1] == null && _types[2] == null))
            {
                return "<b>GHOST RADAR</b>\n<color=#8E9BAE>No ghosts in this game build</color>";
            }
            var sb = new StringBuilder(160);
            sb.Append("<b>GHOST RADAR</b>  <color=#8E9BAE>").Append(_found.Count).Append(" found</color>");
            if (_found.Count == 0) sb.Append("\n<color=#8E9BAE>None nearby. They roam spooky maps.</color>");
            for (int i = 0; i < _found.Count && i < 4; i++)
            {
                if (_found[i].Key == null) continue;
                sb.Append("\n<color=#").Append(ColorUtility.ToHtmlStringRGB(Colors[_found[i].Value])).Append(">●</color> ")
                  .Append(Labels[_found[i].Value]).Append("  ")
                  .Append(Distance(_found[i].Key).ToString("0", CultureInfo.InvariantCulture)).Append(" m");
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Snake Wall Breaker: the update's Hard mode drops walls on the snake
    /// board. This keeps the board clear (your own computer screen only).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Snake")]
    public sealed class SnakeWallBreakerMod : Mod
    {
        private int _cleared;

        public SnakeWallBreakerMod()
        {
            Name = "Snake Wall Breaker";
            isToggle = true;
            AddSetting(ModSetting.Info("cleared", "Walls broken", "Hard-mode walls removed this session",
                () => _cleared.ToString(CultureInfo.InvariantCulture)));
        }

        public override void Update()
        {
            if (!SnakeGame.Ready || !SnakeGame.InSnake) return;
            HashSet<Vector2Int> walls = SnakeGame.ReadWalls();
            if (walls == null || walls.Count == 0) return;
            _cleared += walls.Count;
            walls.Clear();
        }
    }

    /// <summary>
    /// Banana Mail HUD: the update added in-game mail on the computer. This
    /// shows your unread count and the newest subjects without walking to a
    /// computer, and the settings page can mark everything read.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class BananaMailOverlay : OverlayMod
    {
        private static FieldInfo _readIds;

        public BananaMailOverlay()
        {
            Name = "Banana Mail";
            DefaultAnchor = HudAnchor.TopLeft;
            DefaultSlot = 7;
            Design = HudDesign.WindowCard;
            AccentColor = new Color(1f, 0.85f, 0.25f, 1f);
            BadgeIcon = CascadeIcon.Bell;
            CardWidth = 330f;
            CardHeight = 120f;
            FontSize = 16f;
            AutoSize = true;
            RefreshInterval = 1f;
            AddSetting(ModSetting.Info("status", "Mail status", "Loaded from the game's title data",
                () => BananaMail.Status + " · " + BananaMail.Unread + " unread"));
        }

        protected override string Build()
        {
            BananaMail.BananaMailMessage[] messages = BananaMail.Messages;
            var sb = new StringBuilder(200);
            sb.Append("<b>BANANA MAIL</b>  ");
            if (BananaMail.Status != BananaMail.BananaMailStatus.ready || messages == null)
            {
                sb.Append("<color=#8E9BAE>").Append(BananaMail.Status).Append("…</color>");
                return sb.ToString();
            }
            sb.Append(BananaMail.Unread > 0 ? "<color=#FFD940>" + BananaMail.Unread + " unread</color>" : "<color=#8E9BAE>all read</color>");

            HashSet<int> read = ReadIds();
            int shown = 0;
            for (int i = 0; i < messages.Length && shown < 3; i++)
            {
                BananaMail.BananaMailMessage m = messages[i];
                if (m == null) continue;
                string subject = !string.IsNullOrEmpty(m.Subject) ? m.Subject : m.SubjectKey;
                if (string.IsNullOrEmpty(subject)) continue;
                bool unread = read != null && !read.Contains(m.GetId());
                sb.Append("\n").Append(unread ? "<color=#FFD940>●</color> " : "<color=#8E9BAE>○</color> ")
                  .Append(Trim(subject, 38));
                shown++;
            }
            return sb.ToString();
        }

        internal static HashSet<int> ReadIds()
        {
            try
            {
                if (_readIds == null) _readIds = typeof(BananaMail).GetField("readMessageIds", BindingFlags.NonPublic | BindingFlags.Static);
                return _readIds != null ? _readIds.GetValue(null) as HashSet<int> : null;
            }
            catch
            {
                return null;
            }
        }

        private static string Trim(string text, int max)
        {
            text = text.Replace('\n', ' ');
            return text.Length <= max ? text : text.Substring(0, max - 1) + "…";
        }
    }

    /// <summary>Marks every Banana Mail message as read (local only).</summary>
    [ModCategory("Overlays")]
    public sealed class BananaMailReadAllMod : Mod
    {
        public BananaMailReadAllMod()
        {
            Name = "Mark Mail Read";
        }

        public override void Execute()
        {
            BananaMail.BananaMailMessage[] messages = BananaMail.Messages;
            if (BananaMail.Status != BananaMail.BananaMailStatus.ready || messages == null)
            {
                ModKit.Notify("Banana Mail", "Mail is not loaded yet");
                return;
            }
            int before = BananaMail.Unread;
            for (int i = 0; i < messages.Length; i++)
            {
                if (messages[i] != null) BananaMail.MarkMessageRead(messages[i].GetId());
            }
            ModKit.Notify("Banana Mail", (before - BananaMail.Unread) + " message(s) marked read");
        }
    }

    /// <summary>
    /// Catch Assist: the update lets you catch snowballs and slingshot
    /// projectiles by grabbing as they pass your hand. This widens that catch
    /// zone. Catches are sent to other players by the game, so this sits in
    /// the Game category (blocked outside modded lobbies when Modded
    /// Protection is on).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class CatchAssistMod : Mod
    {
        private float _multiplier = 2.5f;
        private float _nextScan;
        private readonly Dictionary<CatchableProjectile, float> _original = new Dictionary<CatchableProjectile, float>();

        public CatchAssistMod()
        {
            Name = "Catch Assist";
            isToggle = true;
            AddSetting(ModSetting.Slider("multiplier", "Catch zone", "How much bigger the grab-to-catch zone is",
                1f, 5f, () => _multiplier, v => _multiplier = v, v => v.ToString("0.0", CultureInfo.InvariantCulture) + "×"));
            AddSetting(ModSetting.Info("how", "How to catch", "Grip with an empty hand as a snowball or slingshot shot flies past",
                () => _original.Count + " catchable projectiles tracked"));
        }

        public override void OnEnable()
        {
            _nextScan = 0f;
        }

        public override void OnDisable()
        {
            foreach (KeyValuePair<CatchableProjectile, float> pair in _original)
            {
                if (pair.Key != null) pair.Key.catchRadius = pair.Value;
            }
            _original.Clear();
        }

        public override void Update()
        {
            if (Time.time < _nextScan) return;
            _nextScan = Time.time + 1f;

            CatchableProjectile[] all = UnityEngine.Object.FindObjectsByType<CatchableProjectile>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                CatchableProjectile projectile = all[i];
                if (projectile == null) continue;
                float baseRadius;
                if (!_original.TryGetValue(projectile, out baseRadius))
                {
                    baseRadius = projectile.catchRadius;
                    _original[projectile] = baseRadius;
                }
                projectile.catchRadius = baseRadius * _multiplier;
            }
        }
    }
}
