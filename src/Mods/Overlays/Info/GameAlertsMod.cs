using System;
using NonsenseMenu.Mods.Core;
using HarmonyLib;
using UnityEngine;

namespace NonsenseMenu.Mods.Overlays
{
    /// <summary>
    /// Quest &amp; Server Pop-ups: a Nonsense notification when you finish a
    /// quest, and when the game shows a server announcement. Idea from
    /// SpUtilities by Spanky (MIT).
    /// </summary>
    [PluginToggleable]
    [ModCategory("Overlays")]
    public sealed class GameAlertsMod : Mod
    {
        internal static bool Quests = true;
        private bool _announcements = true;

        private static Harmony _harmony;
        private static bool _active;

        private bool _wasActive;
        private float _nextCheck;
        private float _nextFind;
        private AnnouncementManager _manager;

        public GameAlertsMod()
        {
            Name = "Quest & Server Pop-ups";
            isToggle = true;
            AddSetting(ModSetting.Toggle("quests", "Quest complete", "A pop-up with the quest's name when you finish one",
                () => Quests, v => Quests = v));
            AddSetting(ModSetting.Toggle("news", "Server announcements", "A pop-up when the game shows a server message",
                () => _announcements, v => _announcements = v));
        }

        public override void OnEnable()
        {
            _active = true;
            _wasActive = false;
            if (_harmony != null) return;
            try
            {
                _harmony = new Harmony("nonsense.game.alerts");
                var target = AccessTools.Method(typeof(ProgressionController), "ReportQuestComplete");
                if (target != null)
                    _harmony.Patch(target, postfix: new HarmonyMethod(typeof(GameAlertsMod), nameof(QuestPostfix)));
                else
                    Plugin.Log?.LogWarning("Quest & Server Pop-ups: quest hook not found (game update?)");
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Quest & Server Pop-ups: " + e.Message);
            }
        }

        public override void OnDisable()
        {
            _active = false;
        }

        private static void QuestPostfix(int questId, bool isDaily)
        {
            if (!_active || !Quests) return;
            try
            {
                string name = null;
                SIProgression progression = SIProgression.Instance;
                if (progression != null && progression.questSourceList != null)
                {
                    RotatingQuest quest = progression.questSourceList.GetQuestById(questId);
                    if (quest != null) name = quest.questName;
                }
                if (string.IsNullOrEmpty(name) || name == "UNNAMED QUEST") name = isDaily ? "Daily quest" : "Weekly quest";
                ModKit.Notify("Quest complete!", name);
            }
            catch
            {
                ModKit.Notify("Quest complete!", isDaily ? "Daily quest" : "Weekly quest");
            }
        }

        public override void Update()
        {
            if (!_announcements || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 1f;
            try
            {
                if (_manager == null && Time.unscaledTime >= _nextFind)
                {
                    _nextFind = Time.unscaledTime + 10f;
                    _manager = UnityEngine.Object.FindFirstObjectByType<AnnouncementManager>();
                }
                AnnouncementManager manager = _manager;
                bool showing = manager != null && manager._announcementActive;
                if (showing && !_wasActive)
                {
                    object data = Traverse.Create(manager).Field("_announcementData").GetValue();
                    string title = data != null ? Traverse.Create(data).Field("AnnouncementTitle").GetValue() as string : null;
                    string body = data != null ? Traverse.Create(data).Field("Message").GetValue() as string : null;
                    if (string.IsNullOrEmpty(title)) title = "Server message";
                    ModKit.Notify(title, string.IsNullOrEmpty(body) ? "The game has a new announcement" : Shorten(body, 140));
                }
                _wasActive = showing;
            }
            catch
            {
                // The game's announcement layout changed: stay quiet.
            }
        }

        private static string Shorten(string text, int max)
        {
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length <= max ? text : text.Substring(0, max - 3) + "...";
        }
    }
}
