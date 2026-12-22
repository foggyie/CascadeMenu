using System;
using System.Collections.Generic;
using NonsenseMenu.Mods.Player;
using GorillaNetworking;
using NonsenseMenu.UI;
using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// Normal ImGui's Room tab, laid out like a classic ImGui room list:
    ///
    ///   [ room code      ] Room Name
    ///   [ MOD          v ] Common codes  [Quick Join]
    ///   [Join] [Leave]  GT Net: InGame | Photon: Joined
    ///   ---------------------------------------------------------
    ///   Room: FZ50 | Region: eu | Players: 9/10 | Ping: 136   > Room properties
    ///   +-------------------------------------------------------+
    ///   | > [Steam] NAME - USERID                               |
    ///   | v [Quest] NAME - USERID                               |
    ///   |     Platform / FPS / Color ... -- Actions -- [Goto]   |
    ///   +-------------------------------------------------------+
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private static readonly string[] CommonCodes = RoomScanner.CommonCodes;
        private static string _roomCode = string.Empty;
        private static int _commonCode;
        private NonsenseTextFieldRow _roomField;
        private bool _dragRoomList;

        private bool IsPlayersPage
        {
            get { return _current != null && (_current.Tag as string) == PlayerActions.PlayersTag; }
        }

        private void DrawNormalRoom(List<Part> parts)
        {
            if (_roomField == null)
            {
                _roomField = new NonsenseTextFieldRow("Room Name", "Room code to join", "CODE", 12,
                    () => _roomCode, value => _roomCode = (value ?? string.Empty).Trim().ToUpperInvariant());
            }

            float field = Mathf.Min(ImGui.GetContentRegionAvail().X * 0.4f, ImGui.GetFontSize() * 14f);
            ImGui.PushID("roombar");
            ImGui.PushItemWidth(field);
            DrawRow(_roomField);

            if (ImGui.BeginCombo("##codes", CommonCodes[_commonCode]))
            {
                for (int i = 0; i < CommonCodes.Length; i++)
                {
                    if (ImGui.Selectable(CommonCodes[i], i == _commonCode)) _commonCode = i;
                }
                ImGui.EndCombo();
            }
            ImGui.PopItemWidth();
            ImGui.SameLine();
            ImGui.TextUnformatted("Common codes");
            ImGui.SameLine();
            if (ImGui.Button("Quick Join")) JoinCode(CommonCodes[_commonCode]);

            NetworkSystem net = NetworkSystem.Instance;
            bool inRoom = net != null && net.InRoom;
            ImGui.PushStyleColor(ImGuiCol.Text, new System.Numerics.Vector4(1f, 0.75f, 0.3f, 1f));
            ImGui.TextWrapped(RoomScanner.Notice);
            ImGui.PopStyleColor();
            if (ImGui.Button("Join")) JoinCode(_roomCode);
            ImGui.SameLine();
            if (ImGui.Button(RoomScanner.Running ? "Stop scan" : "Scan"))
            {
                if (RoomScanner.Running) RoomScanner.Stop();
                else Run(() => RoomScanner.Scan(RoomScanner.Split(_roomCode)));
            }
            Tip("Scan", "Really joins the typed code for a moment (they see you join and leave) to see who is in it, then comes back");
            ImGui.SameLine();
            if (ImGui.Button("Scan common") && !RoomScanner.Running) Run(RoomScanner.ScanCommon);
            Tip("Scan common", string.Join(", ", RoomScanner.CommonCodes));
            ImGui.SameLine();
            if (ImGui.Button(RoomScanner.LobbyListening ? "Stop list" : "List rooms"))
            {
                if (RoomScanner.LobbyListening) RoomScanner.StopLobby();
                else Run(RoomScanner.ListLobby);
            }
            Tip("List rooms", "Photon's public room list without joining anything: code, players and max. Player names only exist inside a room, so this cannot show them.");
            ImGui.SameLine();
            if (!inRoom) ImGui.BeginDisabled();
            if (ImGui.Button("Leave")) Run(() => net.ReturnToSinglePlayer());
            if (!inRoom) ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.TextUnformatted("GT Net: " + (inRoom ? "InGame" : "Offline") + " | Photon: " + PhotonState());
            ImGui.Separator();

            // Room: X | Region | Players | Ping, with the room's properties folded beside it.
            PlayerActions.RoomSnapshot room = PlayerActions.ReadRoomSnapshot();
            int max = 10;
            try { if (net != null && net.CurrentRoom != null) max = net.CurrentRoom.MaxPlayers; } catch { }
            int ping = PlayerActions.LocalPing();
            ImGui.TextUnformatted(inRoom
                ? "Room: " + room.Name + " | Region: " + room.Region + " | Players: " + room.PlayerCount + "/" + max +
                  " | Ping: " + (ping >= 0 ? ping.ToString() : "-")
                : "Not in a room");
            ImGui.SameLine(0f, 20f);
            bool props = ImGui.TreeNodeEx("Room properties##rp", ImGuiTreeNodeFlags.None);
            if (props)
            {
                ImGui.TextUnformatted("Master: " + room.MasterName + (room.LocalIsMaster ? " (you)" : string.Empty));
                ImGui.TextWrapped("Custom props: " + room.CustomProps);
                ImGui.TextWrapped("Special cosmetics: " + room.VerifiedSpecials);
                ImGui.TextWrapped("Modders flagged: " + room.FlaggedNames);
                ImGui.TreePop();
            }
            // Scan results: code, players / max and who.
            if (RoomScanner.Running || RoomScanner.Results.Count > 0)
            {
                bool scan = ImGui.TreeNodeEx("Scan results (" + RoomScanner.Results.Count + ")  -  " + RoomScanner.Status + "##scan",
                    ImGuiTreeNodeFlags.DefaultOpen);
                if (scan)
                {
                    for (int i = 0; i < RoomScanner.Results.Count; i++)
                    {
                        RoomScanner.Result r = RoomScanner.Results[i];
                        ImGui.PushID(i);
                        if (ImGui.SmallButton("Join")) JoinCode(r.Code);
                        ImGui.SameLine();
                        if (r.Players > 0) ImGui.TextWrapped(r.ToString());
                        else ImGui.TextDisabled(r.ToString());
                        ImGui.PopID();
                    }
                    if (!RoomScanner.Running && RoomScanner.Results.Count > 0 && ImGui.SmallButton("Clear results")) RoomScanner.Clear();
                    ImGui.TreePop();
                }
            }
            // Photon's own room list (no joining): code, players / max, open state and mode.
            if (RoomScanner.LobbyListening || RoomScanner.LobbyResults.Count > 0)
            {
                bool lobby = ImGui.TreeNodeEx("Live rooms (" + RoomScanner.LobbyResults.Count + ")  -  " + RoomScanner.LobbyStatus + "##lobby",
                    ImGuiTreeNodeFlags.DefaultOpen);
                if (lobby)
                {
                    int shown = 0;
                    for (int i = 0; i < RoomScanner.LobbyResults.Count && shown < 80; i++)
                    {
                        RoomScanner.LobbyRoom r = RoomScanner.LobbyResults[i];
                        ImGui.PushID(500 + i);
                        if (ImGui.SmallButton("Join")) JoinCode(r.Code);
                        ImGui.SameLine();
                        ImGui.TextWrapped(r.ToString());
                        ImGui.PopID();
                        shown++;
                    }
                    if (RoomScanner.LobbyResults.Count > shown)
                        ImGui.TextDisabled("... " + (RoomScanner.LobbyResults.Count - shown) + " more room(s)");
                    ImGui.TreePop();
                }
            }
            ImGui.PopID();

            // The list, in one bordered box. Other sections fold up under it.
            float h = Mathf.Max(ImGui.GetFrameHeight() * 5f, ImGui.GetContentRegionAvail().Y - 2f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(8f, 8f));
            ImGui.BeginChild("##roomlist", new NVec2(0f, h), ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding, ImGuiWindowFlags.None);
            ImGui.PopStyleVar();
            _normalPanelsNow = true;
            float oldTop = _viewTop, oldHeight = _viewHeight;
            _viewTop = ImGui.GetWindowPos().Y;
            _viewHeight = ImGui.GetWindowHeight();
            PointerScroll(false);

            bool anyPlayers = false;
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                if (!HasPlayers(part)) continue;
                anyPlayers = true;
                ImGui.PushID(part.Index);
                DrawRows(part.Section, part.From, part.To);
                ImGui.PopID();
            }
            if (!anyPlayers) ImGui.TextDisabled(inRoom ? "Nobody else here." : "Join a room to see players.");
            ImGui.Spacing();
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                if (HasPlayers(part) || string.IsNullOrEmpty(part.Title)) continue;
                ImGui.PushID(part.Index);
                if (ImGui.CollapsingHeader(part.Title + "##rx")) DrawRows(part.Section, part.From, part.To);
                ImGui.PopID();
            }

            DragScroll(ref _dragRoomList);
            _viewTop = oldTop;
            _viewHeight = oldHeight;
            ImGui.EndChild();
        }

        private static bool HasPlayers(Part part)
        {
            for (int r = part.From; r < part.To; r++)
            {
                if (part.Section.Rows[r] is NonsensePlayerRow) return true;
            }
            return part.Section.Title == "Player List";
        }

        private static string PhotonState()
        {
            try { return Photon.Pun.PhotonNetwork.NetworkClientState.ToString(); }
            catch { return "Unknown"; }
        }

        private void JoinCode(string code)
        {
            code = (code ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(code))
            {
                _menu.ShowToast("Join Room", "Type a room code first.");
                return;
            }
            Run(() =>
            {
                PhotonNetworkController controller = PhotonNetworkController.Instance;
                if (controller == null)
                {
                    _menu.ShowToast("Join Room", "Not ready yet.");
                    return;
                }
                if (GorillaComputer.instance != null) GorillaComputer.instance.roomToJoin = code;
                controller.AttemptToJoinSpecificRoom(code, JoinType.Solo);
                _menu.ShowToast("Join Room", "Joining " + code);
            });
        }

        /// <summary>Goto: stand next to them.</summary>
        private void GotoPlayer(NetPlayer net, string name)
        {
            Run(() =>
            {
                bool ok = net != null && PlayerActions.TeleportTo(net);
                _menu.ShowToast("Goto", ok ? "Moved next to " + name : "That player's rig is not ready.");
            });
        }
    }
}
