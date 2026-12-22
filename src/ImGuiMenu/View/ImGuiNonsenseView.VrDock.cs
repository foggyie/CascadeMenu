using ImGuiNET;
using UnityEngine;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace NonsenseMenu.ImGuiMenu
{
    /// <summary>
    /// VR only: a small switch in the panel's bottom-right corner to move the
    /// menu between a floating screen and your wrist (and pick the wrist),
    /// so you never have to dig through Settings for it. It is its own little
    /// window on top of the menu, so it works with every menu look.
    /// </summary>
    internal sealed partial class ImGuiNonsenseView
    {
        private const int DisplayAuto = 0;      // floating panel in VR
        private const int DisplayHeldWrist = 4; // locked to the wrist like a tablet

        /// <summary>Screen X where the VR dock begins; float.MaxValue when there is no dock.</summary>
        private float _vrDockLeft = float.MaxValue;

        /// <summary>Right edge a bottom tab row may use so it doesn't run under the VR dock.</summary>
        private float BottomRowRight(float right) => Mathf.Min(right, _vrDockLeft - 8f);

        private bool OnWrist
        {
            get
            {
                if (_config == null) return false;
                int mode = _config.ImGuiDisplay.Value;
                return mode == 3 || mode == 4;
            }
        }

        private void DrawVrDock(int width, int height)
        {
            if (_config == null) return;
            ImGuiStylePtr style = ImGui.GetStyle();
            Color accent = ImGuiStyleBuilder.Accent(_config);
            float pad = 12f;

            ImGui.SetNextWindowPos(new NVec2(width - pad, height - pad), ImGuiCond.Always, new NVec2(1f, 1f));
            ImGui.SetNextWindowBgAlpha(0.92f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 14f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new NVec2(6f, 6f));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new NVec2(4f, 4f));
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 10f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
            bool open = ImGui.Begin("##vrdock", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize |
                                                ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing |
                                                ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove);
            ImGui.PopStyleVar(5);
            if (!open)
            {
                ImGui.End();
                return;
            }

            // Remember where the dock starts so bottom tab rows can stop short of it (next frame).
            _vrDockLeft = ImGui.GetWindowPos().X;

            bool wrist = OnWrist;
            if (DockButton("Floating", !wrist, accent))
            {
                _deferred = () =>
                {
                    _config.ImGuiDisplay.Value = DisplayAuto;
                    ImGuiBridge.Recenter();
                };
            }
            Tip("Floating screen", "The menu floats in front of you. Grip it to move it.");
            ImGui.SameLine();
            if (DockButton("Wrist", wrist, accent))
            {
                _deferred = () =>
                {
                    _config.ImGuiDisplay.Value = DisplayHeldWrist;
                    ImGuiBridge.Recenter();
                };
            }
            Tip("On your wrist", "The menu rides on your wrist and turns with it. Point and click with the other hand. Grip it to move it to another spot on your arm.");

            if (wrist)
            {
                // Which wrist: only shown while it's on one.
                ImGui.SameLine(0f, 10f);
                bool right = _config.ImGuiWristHand.Value == 1;
                if (DockButton("L", !right, accent))
                {
                    _deferred = () =>
                    {
                        _config.ImGuiWristHand.Value = 0;
                        ImGuiBridge.Recenter();
                    };
                }
                Tip("Left wrist", "Wear the menu on your left wrist, click with your right hand");
                ImGui.SameLine();
                if (DockButton("R", right, accent))
                {
                    _deferred = () =>
                    {
                        _config.ImGuiWristHand.Value = 1;
                        ImGuiBridge.Recenter();
                    };
                }
                Tip("Right wrist", "Wear the menu on your right wrist, click with your left hand");
            }
            ImGui.End();
        }

        /// <summary>A segment of the switch: filled with the accent color when it's the current choice.</summary>
        private bool DockButton(string label, bool on, Color accent)
        {
            float h = Mathf.Round(ImGui.GetFrameHeight() * 1.25f);
            float w = Mathf.Max(h, ImGui.CalcTextSize(label).X + 26f);
            if (on)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(accent.r, accent.g, accent.b, 0.85f));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new NVec4(accent.r, accent.g, accent.b, 1f));
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, new NVec4(accent.r, accent.g, accent.b, 1f));
                // Light accents (e.g. #D9E0F2) need dark text or the label vanishes.
                float luma = 0.2126f * accent.r + 0.7152f * accent.g + 0.0722f * accent.b;
                ImGui.PushStyleColor(ImGuiCol.Text, luma > 0.55f ? new NVec4(0.06f, 0.07f, 0.09f, 1f) : new NVec4(1f, 1f, 1f, 1f));
            }
            else
            {
                ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
                NVec4 frame = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
                ImGui.PushStyleColor(ImGuiCol.Button, new NVec4(frame.X, frame.Y, frame.Z, Mathf.Max(0.6f, frame.W)));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBgHovered]);
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBgActive]);
            }
            ImGui.PushFont(_host.FontBold);
            bool clicked = ImGui.Button(label + "##dock", new NVec2(w, h));
            ImGui.PopFont();
            ImGui.PopStyleColor(4);
            return clicked && !on;
        }
    }
}
