using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Core;
using GorillaTagScripts;
using UnityEngine;

namespace NonsenseMenu.Mods.Game
{
    /// <summary>
    /// Block Gun (Monke Blocks / Shared Blocks): hold grip to aim the GunLib
    /// beam, pull the trigger and a block from the dispenser shelves drops
    /// where the beam hits.
    ///
    /// The game no longer lets anyone create blocks from nothing (its
    /// RequestCreatePiece is empty), so this takes the block a shelf is
    /// showing, the same way a player grabbing it would, and drops it at the
    /// beam. The shelves refill on their own and the room's block budget
    /// still applies.
    ///
    /// The room's host checks that your hand is near the block for both the
    /// grab and the drop, so from a distance this only goes through when you
    /// are the host (your own private room). It does not fake hand positions
    /// to get past that check.
    /// </summary>
    [PluginToggleable]
    [ModCategory("Game")]
    public sealed class BlockGunMod : Mod
    {
        private readonly Action<RaycastHit, VRRig, NetPlayer> _fire;
        private readonly List<string> _types = new List<string>();
        private int _picked = -1;           // -1 = any block
        private float _lift = 0.15f;

        private BuilderTable _table;
        private float _nextFind;
        private BuilderPiece _pending;
        private Vector3 _dropAt;
        private Quaternion _dropRot;
        private float _pendingUntil;
        private int _dropped;

        public BlockGunMod()
        {
            Name = "Block Gun";
            isToggle = true;
            _fire = Fire;
            AddSetting(ModSetting.Info("block", "Block", "What the trigger drops", () => _picked < 0 || _picked >= _types.Count ? "Any block on the shelves" : _types[_picked]));
            AddSetting(ModSetting.Button("next", "Next block", "Pick the next kind of block the shelves are showing", "Next", () => Step(1)));
            AddSetting(ModSetting.Button("prev", "Previous block", "Pick the previous kind", "Back", () => Step(-1)));
            AddSetting(ModSetting.Button("any", "Any block", "Use whatever block is on the shelves", "Any", () => _picked = -1));
            AddSetting(ModSetting.Slider("lift", "Drop height", "How far above the spot the block appears",
                0f, 1.5f, () => _lift, v => _lift = v, v => v.ToString("0.00") + " m"));
            AddSetting(ModSetting.Info("status", "Status", "Whether it can drop blocks here", StatusText));
        }

        public override void OnEnable()
        {
            _dropped = 0;
            _pending = null;
        }

        public override void Update()
        {
            NonsenseMenu.Mods.Tools.GunLib.Update(_fire, 0.35f);
            FinishDrop();
        }

        public override void OnDisable()
        {
            NonsenseMenu.Mods.Tools.GunLib.Cleanup();
            _pending = null;
        }

        // ------------------------------------------------------------------

        private void Fire(RaycastHit hit, VRRig rig, NetPlayer player)
        {
            string why = WhyNot();
            if (why != null)
            {
                ModKit.Notify("Block Gun", why);
                return;
            }
            if (hit.collider == null)
            {
                ModKit.Notify("Block Gun", "Aim at the ground or a build");
                return;
            }
            Vector3 at = hit.point + hit.normal * _lift;
            if (!_table.ValidatePositionInArea(at))
            {
                ModKit.Notify("Block Gun", "That spot is outside the blocks area");
                return;
            }
            BuilderPiece piece = PickPiece();
            if (piece == null)
            {
                ModKit.Notify("Block Gun", "No block of that kind on the shelves right now (they refill)");
                return;
            }
            try
            {
                _table.RequestGrabPiece(piece, false, Vector3.zero, Quaternion.identity);
                _pending = piece;
                _dropAt = at;
                Vector3 flat = Vector3.ProjectOnPlane(hit.point - Camera.main.transform.position, Vector3.up);
                _dropRot = flat.sqrMagnitude > 0.001f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : Quaternion.identity;
                _pendingUntil = Time.unscaledTime + 2f;
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Block Gun grab: " + e.Message);
            }
        }

        /// <summary>Once the grab has gone through (the block is ours), drop it at the spot.</summary>
        private void FinishDrop()
        {
            if (_pending == null) return;
            if (_table == null || Time.unscaledTime > _pendingUntil)
            {
                ModKit.Notify("Block Gun", "The room didn't hand over the block");
                _pending = null;
                return;
            }
            NetworkSystem net = NetworkSystem.Instance;
            int me = net != null && net.LocalPlayer != null ? net.LocalPlayer.ActorNumber : -1;
            if (_pending.heldByPlayerActorNumber != me) return;
            if (_pending.state != BuilderPiece.State.Grabbed && _pending.state != BuilderPiece.State.GrabbedLocal) return;
            try
            {
                _table.RequestDropPiece(_pending, _dropAt, _dropRot, Vector3.zero, Vector3.zero);
                _dropped++;
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("Block Gun drop: " + e.Message);
            }
            _pending = null;
        }

        // ------------------------------------------------------------------

        private BuilderTable Table()
        {
            if (_table != null && _table.IsInBuilderZone()) return _table;
            if (Time.unscaledTime < _nextFind) return null;
            _nextFind = Time.unscaledTime + 1f;
            _table = null;
            foreach (BuilderTable table in UnityEngine.Object.FindObjectsByType<BuilderTable>(FindObjectsSortMode.None))
            {
                if (table != null && table.IsInBuilderZone()) { _table = table; break; }
            }
            return _table;
        }

        private string WhyNot()
        {
            BuilderTable table = Table();
            if (table == null) return "Go to Monke Blocks / Shared Blocks first";
            if (table.GetTableState() != BuilderTable.TableState.Ready) return "The blocks table is still loading";
            if (!table.isTableMutable) return "Blocks can't be changed in this room";
            NetworkSystem net = NetworkSystem.Instance;
            if (net == null || !net.InRoom) return "Join a room first";
            if (!net.IsMasterClient) return "Only works when you are the room's host (your own private room): the host checks your hand is near the block";
            if (_pending != null) return "Still dropping the last block";
            return null;
        }

        private BuilderPiece PickPiece()
        {
            RefreshTypes();
            string want = _picked >= 0 && _picked < _types.Count ? _types[_picked] : null;
            foreach (BuilderPiece piece in _table.pieces)
            {
                if (piece == null || piece.state != BuilderPiece.State.OnShelf) continue;
                if (want != null && NameOf(piece) != want) continue;
                return piece;
            }
            return null;
        }

        private void RefreshTypes()
        {
            if (Table() == null) return;
            string keep = _picked >= 0 && _picked < _types.Count ? _types[_picked] : null;
            _types.Clear();
            foreach (BuilderPiece piece in _table.pieces)
            {
                if (piece == null || piece.state != BuilderPiece.State.OnShelf) continue;
                string name = NameOf(piece);
                if (!_types.Contains(name)) _types.Add(name);
            }
            _types.Sort(StringComparer.OrdinalIgnoreCase);
            _picked = keep != null ? _types.IndexOf(keep) : -1;
        }

        private void Step(int by)
        {
            RefreshTypes();
            if (_types.Count == 0)
            {
                ModKit.Notify("Block Gun", "No blocks on the shelves here");
                return;
            }
            _picked = _picked < 0 ? (by > 0 ? 0 : _types.Count - 1) : (_picked + by + _types.Count) % _types.Count;
            ModKit.Notify("Block Gun", _types[_picked]);
        }

        private static string NameOf(BuilderPiece piece)
        {
            string name = !string.IsNullOrEmpty(piece.displayName) ? piece.displayName : piece.name;
            int cut = name.IndexOf("(Clone)", StringComparison.Ordinal);
            return (cut > 0 ? name.Substring(0, cut) : name).Trim();
        }

        private string StatusText()
        {
            if (!Enabled) return "Off";
            string why = WhyNot();
            return (why ?? "Ready: hold grip to aim, trigger to drop") + " · dropped " + _dropped;
        }
    }
}
