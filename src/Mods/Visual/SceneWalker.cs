using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NonsenseMenu.Mods.Visual
{
    /// <summary>
    /// Walks every object of the loaded scenes a few thousand at a time, so a
    /// whole-map search is spread over many frames instead of one long hitch.
    /// Each object can carry a flag down to its children (for example "inside
    /// the holiday forest"); the visitor decides whether to go deeper.
    /// </summary>
    internal sealed class SceneWalker
    {
        /// <summary>What to do after looking at one object.</summary>
        internal struct Visit
        {
            public bool Descend;
            public bool ChildFlag;
        }

        private readonly Stack<KeyValuePair<Transform, bool>> _stack = new Stack<KeyValuePair<Transform, bool>>();
        private string _scenes = string.Empty;
        private float _nextWalk;

        internal bool Busy { get { return _stack.Count > 0; } }

        /// <summary>A key that changes when a map loads or unloads.</summary>
        internal static string LoadedScenes()
        {
            var b = new System.Text.StringBuilder();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) b.Append(scene.handle).Append(',');
            }
            return b.ToString();
        }

        /// <summary>
        /// Starts a new walk when the loaded maps changed (or every
        /// <paramref name="every"/> seconds), then visits up to
        /// <paramref name="budget"/> objects. Returns true on the frame a walk finishes.
        /// </summary>
        internal bool Tick(Func<Transform, bool, Visit> visit, bool startFlag, int budget = 2500, float every = 45f)
        {
            if (!Busy)
            {
                string scenes = LoadedScenes();
                if (scenes == _scenes && Time.unscaledTime < _nextWalk) return false;
                _scenes = scenes;
                _nextWalk = Time.unscaledTime + every;
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (GameObject root in scene.GetRootGameObjects())
                        _stack.Push(new KeyValuePair<Transform, bool>(root.transform, startFlag));
                }
                if (!Busy) return false;
            }

            for (int n = 0; n < budget && _stack.Count > 0; n++)
            {
                KeyValuePair<Transform, bool> item = _stack.Pop();
                Transform t = item.Key;
                if (t == null) continue;
                Visit v = visit(t, item.Value);
                if (!v.Descend) continue;
                for (int i = t.childCount - 1; i >= 0; i--)
                    _stack.Push(new KeyValuePair<Transform, bool>(t.GetChild(i), v.ChildFlag));
            }
            return !Busy;
        }

        /// <summary>Forget the current walk; the next Tick starts over.</summary>
        internal void Reset()
        {
            _stack.Clear();
            _scenes = string.Empty;
            _nextWalk = 0f;
        }
    }
}
