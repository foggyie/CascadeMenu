using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using CascadeMenu.Menu;
using CascadeMenu.UI;
using GorillaNetworking;
using UnityEngine;

namespace CascadeMenu.Mods.Cosmetics
{
    /// <summary>
    /// "New Cosmetics": what a game update added to the cosmetic catalog.
    ///
    /// The game has no "new" flag, so Cascade remembers every cosmetic it has
    /// seen (Cascade config folder, known_cosmetics.txt). When the catalog
    /// contains items it has never seen, those are this update's new cosmetics:
    /// they get a page (with pictures, Try on and Cart) and one notification.
    /// They stay listed until the next update brings newer ones, or you press
    /// "Mark all as seen". The very first run only learns today's catalog.
    /// </summary>
    internal static class NewCosmetics
    {
        internal const string Tag = "cascade.cosmetics.new";
        internal const string Title = "New Cosmetics";

        private static readonly List<string> NewIds = new List<string>();
        private static bool _checked;
        private static bool _firstRun;
        private static int _catalogSize;
        private static string _detectedOn = string.Empty;
        private static float _nextCheck;

        private static string Folder
        {
            get
            {
                string root = !string.IsNullOrEmpty(Paths.ConfigPath)
                    ? Paths.ConfigPath
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BepInEx", "config");
                return Path.Combine(root, "CascadeMenu");
            }
        }

        private static string KnownPath { get { return Path.Combine(Folder, "known_cosmetics.txt"); } }
        private static string NewPath { get { return Path.Combine(Folder, "new_cosmetics.txt"); } }

        internal static int Count { get { return NewIds.Count; } }

        /// <summary>Cheap: checks every few seconds until the catalog has loaded once.</summary>
        internal static void Tick()
        {
            if (_checked || Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 5f;
            try { Check(); }
            catch (Exception exception) { Plugin.Log?.LogWarning("New cosmetics check failed: " + exception.Message); }
        }

        private static void Check()
        {
            CosmeticsController controller = CosmeticsController.instance;
            if (controller == null || !controller.allCosmeticsDict_isInitialized || controller.allCosmetics == null) return;
            List<CosmeticsController.CosmeticItem> all = controller.allCosmetics;
            if (all.Count < 50) return; // still loading

            var ids = new List<string>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                CosmeticsController.CosmeticItem item = all[i];
                if (item.isNullItem || string.IsNullOrEmpty(item.itemName)) continue;
                ids.Add(item.itemName);
            }
            _catalogSize = ids.Count;
            _checked = true;

            Directory.CreateDirectory(Folder);
            if (!File.Exists(KnownPath))
            {
                // First run: learn today's catalog; the next update will be compared to it.
                _firstRun = true;
                File.WriteAllLines(KnownPath, ids.ToArray());
                return;
            }

            var known = new HashSet<string>(File.ReadAllLines(KnownPath), StringComparer.Ordinal);
            var added = new List<string>();
            for (int i = 0; i < ids.Count; i++)
            {
                if (!known.Contains(ids[i])) added.Add(ids[i]);
            }

            if (added.Count > 0)
            {
                NewIds.Clear();
                NewIds.AddRange(added);
                _detectedOn = DateTime.Now.ToString("yyyy-MM-dd");
                var lines = new List<string> { "# " + _detectedOn };
                lines.AddRange(added);
                File.WriteAllLines(NewPath, lines.ToArray());
                foreach (string id in added) known.Add(id);
                File.WriteAllLines(KnownPath, new List<string>(known).ToArray());
                StandaloneNotificationOverlay.Notify("New cosmetics",
                    added.Count + (added.Count == 1 ? " new cosmetic" : " new cosmetics") + " in this update. Open Cosmetics > New Cosmetics.");
                CascadeMenuBehaviour menu = CascadeMenuBehaviour.Instance;
                if (menu != null) menu.QueueRebuild();
                return;
            }

            // No change: keep showing the last update's list.
            LoadSaved();
        }

        private static void LoadSaved()
        {
            NewIds.Clear();
            if (!File.Exists(NewPath)) return;
            foreach (string line in File.ReadAllLines(NewPath))
            {
                string id = line.Trim();
                if (id.Length == 0) continue;
                if (id.StartsWith("#")) { _detectedOn = id.TrimStart('#', ' '); continue; }
                NewIds.Add(id);
            }
        }

        private static void MarkSeen()
        {
            NewIds.Clear();
            try { if (File.Exists(NewPath)) File.Delete(NewPath); } catch { }
        }

        // -----------------------------------------------------------------
        // Page
        // -----------------------------------------------------------------
        internal static CascadePage BuildPage(CascadeMenuBehaviour menu)
        {
            Tick();
            var page = new CascadePage(Title, "What the latest game update added", CascadeIcon.Sparkle);
            page.Tag = Tag;

            CosmeticsController controller = CosmeticsController.instance;
            bool ready = controller != null && controller.allCosmeticsDict_isInitialized && controller.allCosmetics != null;
            if (!ready)
            {
                page.Section("New in this update", "Waiting for the cosmetics service")
                    .Label("Not loaded yet", "Cosmetics load a few seconds after you start the game", "-");
                return page;
            }

            var items = new List<CosmeticsController.CosmeticItem>();
            for (int i = 0; i < NewIds.Count; i++)
            {
                CosmeticsController.CosmeticItem item;
                if (TryFind(controller, NewIds[i], out item)) items.Add(item);
            }

            string description = items.Count > 0
                ? items.Count + (items.Count == 1 ? " new item" : " new items") + (string.IsNullOrEmpty(_detectedOn) ? string.Empty : " - found " + _detectedOn)
                : "Nothing new since Cascade last looked";
            CascadeSection section = page.Section("New in this update", description);
            if (items.Count == 0)
            {
                section.Label(_firstRun ? "Watching for updates" : "No new cosmetics",
                    _firstRun
                        ? "Cascade just remembered today's " + _catalogSize + " cosmetics. After the next game update, the new ones show up here."
                        : "When a game update adds cosmetics, they show up here with a notification.",
                    _catalogSize + " known");
            }
            else
            {
                for (int i = 0; i < items.Count; i++) AddRow(section, menu, controller, items[i]);
                section.Button("Mark all as seen", "Clear this list until the next update", "Clear", () =>
                {
                    MarkSeen();
                    menu.QueueRebuild();
                }, false);
            }

            // Right away (even on the first run): the end of the game's list,
            // which is usually where the newest cosmetics are added.
            List<CosmeticsController.CosmeticItem> all = controller.allCosmetics;
            CascadeSection latest = page.Section("Latest in the catalog", "The last items in the game's list (usually the newest)");
            int shown = 0;
            for (int i = all.Count - 1; i >= 0 && shown < 15; i--)
            {
                CosmeticsController.CosmeticItem item = all[i];
                if (item.isNullItem || string.IsNullOrEmpty(item.itemName)) continue;
                AddRow(latest, menu, controller, item);
                shown++;
            }
            return page;
        }

        private static bool TryFind(CosmeticsController controller, string id, out CosmeticsController.CosmeticItem found)
        {
            found = default(CosmeticsController.CosmeticItem);
            List<CosmeticsController.CosmeticItem> all = controller.allCosmetics;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].itemName == id) { found = all[i]; return true; }
            }
            return false;
        }

        private static void AddRow(CascadeSection section, CascadeMenuBehaviour menu, CosmeticsController controller, CosmeticsController.CosmeticItem item)
        {
            string name = CosmeticBrowser.DisplayName(item);
            bool owned = CosmeticBrowser.IsOwned(controller, item);
            bool inCart = CosmeticBrowser.InCart(controller, item);
            bool available = item.canTryOn;
            string subtitle = CosmeticBrowser.CategoryName(item.itemCategory) + " - " +
                              (available ? (item.cost <= 0 ? "free" : item.cost + " rocks") : "not for sale") +
                              (owned ? " - owned" : string.Empty);
            CosmeticsController.CosmeticItem captured = item;
            section.Cosmetic(name, subtitle, item.itemPicture, owned, inCart, available,
                () =>
                {
                    bool ok = CosmeticBrowser.TryOn(captured);
                    menu.ShowToast(ok ? "Try on" : "Not available", ok ? name : "This item cannot be equipped right now.");
                },
                () =>
                {
                    bool added = CosmeticShop.ToggleCart(controller, captured);
                    menu.ShowToast(added ? "Added to cart" : "Removed from cart", name);
                    menu.QueueRebuild();
                });
        }
    }
}
