using NonsenseMenu.Menu;
using UnityEngine;

namespace NonsenseMenu.UI
{
    /// <summary>
    /// A live camera on another player for the player card: from their eyes
    /// (first person), behind them (third person) or facing them (front).
    /// Renders into a small texture about 30 times a second, only while the
    /// card is open. Only you see it.
    /// </summary>
    internal sealed class NonsensePlayerCam
    {
        internal const int FirstPerson = 0, ThirdPerson = 1, Front = 2;

        private const int Width = 640, Height = 360;
        private GameObject _go;
        private Camera _camera;
        private RenderTexture _texture;
        private float _next;
        private Vector3 _smoothPos;
        private Quaternion _smoothRot = Quaternion.identity;
        private bool _hasSmooth;
        private int _lastMode = -1;

        internal Texture Texture
        {
            get { return _texture; }
        }

        internal void Render(VRRig rig, int mode)
        {
            if (rig == null) return;
            if (!Ensure()) return;
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f / 30f;

            Transform head = rig.headConstraint != null ? rig.headConstraint : rig.transform;
            float scale = rig.scaleFactor > 0.01f ? rig.scaleFactor : 1f;
            Vector3 flat = head.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.001f) flat = rig.transform.forward;
            flat.Normalize();

            Vector3 pos;
            Quaternion rot;
            switch (mode)
            {
                case ThirdPerson:
                    pos = head.position - flat * (1.5f * scale) + Vector3.up * (0.55f * scale);
                    rot = Quaternion.LookRotation(head.position + Vector3.up * 0.1f * scale - pos, Vector3.up);
                    _camera.fieldOfView = 60f;
                    break;
                case Front:
                    pos = head.position + flat * (1.3f * scale) + Vector3.up * (0.08f * scale);
                    rot = Quaternion.LookRotation(head.position - pos, Vector3.up);
                    _camera.fieldOfView = 50f;
                    break;
                default:
                    pos = head.position + head.forward * (0.1f * scale);
                    rot = head.rotation;
                    _camera.fieldOfView = 80f;
                    break;
            }

            // Third person / front glide a little; first person stays locked to the eyes.
            if (!_hasSmooth || mode != _lastMode || mode == FirstPerson)
            {
                _smoothPos = pos;
                _smoothRot = rot;
                _hasSmooth = true;
            }
            else
            {
                _smoothPos = Vector3.Lerp(_smoothPos, pos, 0.35f);
                _smoothRot = Quaternion.Slerp(_smoothRot, rot, 0.35f);
            }
            _lastMode = mode;

            _go.transform.SetPositionAndRotation(_smoothPos, _smoothRot);
            _camera.nearClipPlane = mode == FirstPerson ? 0.03f * scale : 0.05f;

            Camera main = NonsenseMenuBehaviour.ResolveViewCamera();
            if (main != null) _camera.cullingMask = main.cullingMask;

            try { _camera.Render(); }
            catch (System.Exception e) { Debug.LogWarning("[Nonsense] Player cam: " + e.Message); }
        }

        private bool Ensure()
        {
            if (_camera != null && _texture != null) return true;
            _go = new GameObject("NonsensePlayerCam");
            if (Plugin.Root != null) _go.transform.SetParent(Plugin.Root.transform, false);
            _camera = _go.AddComponent<Camera>();
            _camera.enabled = false;              // rendered by hand, only while the card is open
            _camera.clearFlags = CameraClearFlags.Skybox;
            _camera.farClipPlane = 400f;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.depth = -100f;
            _texture = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32)
            {
                name = "Nonsense Player Cam",
                hideFlags = HideFlags.HideAndDontSave,
                antiAliasing = 1
            };
            _texture.Create();
            _camera.targetTexture = _texture;
            return true;
        }

        internal void Dispose()
        {
            if (_camera != null) _camera.targetTexture = null;
            if (_go != null) Object.Destroy(_go);
            if (_texture != null)
            {
                _texture.Release();
                Object.Destroy(_texture);
            }
            _go = null;
            _camera = null;
            _texture = null;
            _hasSmooth = false;
        }
    }
}
