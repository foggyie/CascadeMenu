using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using NonsenseMenu.Mods.Core;
using NonsenseMenu.Mods.Snake;
using NonsenseMenu.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace NonsenseMenu.Mods.Fun
{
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
            BadgeIcon = NonsenseIcon.Bell;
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
}
