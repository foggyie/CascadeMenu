using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace NonsenseMenu.Menu.Skins
{
    /// <summary>
    /// Stops Gorilla Tag's snap/smooth turning while a menu uses the thumbstick
    /// (Fateful scrolls and switches tabs with it). Uses the game's own turning
    /// override, so turning comes straight back when the lock is released.
    /// </summary>
    internal sealed class FatefulTurnLock : MonoBehaviour, ISnapTurnOverride
    {
        private static FatefulTurnLock _instance;
        private static bool _locked;
        private GorillaSnapTurn _registered;

        internal static bool Locked => _locked;

        public bool TurnOverrideActive()
        {
            return _locked;
        }

        internal static void Set(bool locked)
        {
            _locked = locked;
            if (_instance == null)
            {
                if (!locked || Plugin.Root == null) return;
                _instance = Plugin.Root.AddComponent<FatefulTurnLock>();
            }
            _instance.Sync();
        }

        private void Sync()
        {
            try
            {
                GorillaSnapTurn turn = GorillaSnapTurn.CachedSnapTurnRef;
                if (_locked)
                {
                    if (turn == null || turn == _registered) return;
                    if (_registered != null) _registered.UnsetTurningOverride(this);
                    turn.SetTurningOverride(this);
                    _registered = turn;
                }
                else if (_registered != null)
                {
                    _registered.UnsetTurningOverride(this);
                    _registered = null;
                }
            }
            catch (System.Exception exception)
            {
                Plugin.Log?.LogWarning("Fateful turn lock: " + exception.Message);
            }
        }

        private void OnDestroy()
        {
            _locked = false;
            Sync();
            if (_instance == this) _instance = null;
        }
    }
}
