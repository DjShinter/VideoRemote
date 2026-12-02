using ABI.CCK.Components;
using ABI_RC.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace VideoRemote
{
    // A head-locked quad that mirrors a texture straight into the local player's camera.
    // Used both for the "fullscreen" video view and as the display window for the Video Player Cam.
    // Purely local, never networked.
    internal sealed class FullscreenScreen : MonoBehaviour
    {
        internal CVRVideoPlayer VideoPlayer;        // used for validity + default texture
        internal RenderTexture OverrideTexture;     // if set, shown instead of the video texture
        internal float Distance = 0.5f;
        internal float SizeMultiplier = 1f;
        internal bool FillView = true;              // true: fill the FOV; false: use AbsoluteHeight
        internal float AbsoluteHeight = 0.4f;       // world-space height when FillView is false
        internal float OffsetX = 0f;                // head-locked horizontal shift (right is +)
        internal float OffsetY = 0f;                // head-locked vertical shift (up is +)
        internal bool Overlay = false;              // true: draw over the world, under the menus
        internal bool AbovePlayerCam = true;        // overlay only: draw over (true) or under the portable camera

        // Sorting orders the game uses on the UI Internal layer: the portable camera's canvas is 9
        // (its tooltips 10) and every menu is set to 20 at runtime. These sit on either side of
        // the camera and always below the menus.
        private const int SortAbovePlayerCam = 15;
        private const int SortBelowPlayerCam = 5;

        private MeshRenderer _renderer;
        private Material _material;
        private Mesh _mesh;

        private void Awake()
        {
            // The primitive ships with a collider; drop it so the quad can't be grabbed or raycast.
            var col = GetComponent<Collider>();
            if (col != null) Destroy(col);

            _renderer = GetComponent<MeshRenderer>();
            if (_renderer != null)
            {
                _renderer.shadowCastingMode = ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
            }
        }

        // Fields are set right after AddComponent, so the material is built here rather than in Awake.
        private void Start()
        {
            if (_renderer == null) return;
            if (Overlay) SetupOverlay();
            if (_material == null)
            {
                var shader = Shader.Find("Unlit/Texture");
                _material = shader != null ? new Material(shader) : new Material(_renderer.sharedMaterial);
            }
            _renderer.material = _material;
        }

        // Same approach as the game's own menus and camera viewport: put the quad on the UI Internal
        // layer, which the game's UI camera draws after the world with a cleared depth buffer, so
        // nothing in the world (players, walls, props) can cover it. It writes no depth and uses a
        // sorting order below the menus, so every menu stays on top. It also keeps the window out
        // of mirrors and the portable camera's pictures.
        private void SetupOverlay()
        {
            gameObject.layer = CVRLayers.UIInternal;

            var shader = Shader.Find("UI/Default");
            if (shader == null)
            {
                // No depth-free shader available: the layer alone still keeps the world off it.
                var fallback = Shader.Find("Unlit/Texture");
                if (fallback != null) _material = new Material(fallback) { renderQueue = (int)RenderQueue.Background };
                return;
            }

            _material = new Material(shader) { renderQueue = (int)RenderQueue.Transparent };
            _material.SetColor("_Color", Color.white);
            _material.SetVector("_TextureSampleAdd", Vector4.zero);
            ApplyPriority();

            // UI/Default multiplies by vertex colour, which the built-in quad doesn't have.
            var filter = GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                _mesh = Instantiate(filter.sharedMesh);
                var colors = new Color[_mesh.vertexCount];
                for (var i = 0; i < colors.Length; i++) colors[i] = Color.white;
                _mesh.colors = colors;
                filter.sharedMesh = _mesh;
            }
        }

        // Moves the overlay above or below the portable camera. Safe to call while it is showing.
        internal void SetAbovePlayerCam(bool above)
        {
            AbovePlayerCam = above;
            if (Overlay && _material != null) ApplyPriority();
        }

        private void ApplyPriority()
        {
            if (_renderer != null)
            {
                _renderer.sortingLayerID = 0;
                _renderer.sortingOrder = AbovePlayerCam ? SortAbovePlayerCam : SortBelowPlayerCam;
            }
            // Above: nothing on the layer can hide it except the menus, which sort later.
            // Below: the camera's body still covers it where it is in front.
            _material.SetFloat("unity_GUIZTestMode",
                (float)(AbovePlayerCam ? CompareFunction.Always : CompareFunction.LessEqual));
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || VideoPlayer == null || VideoPlayer.Equals(null))
            {
                Destroy(gameObject);
                return;
            }

            var tex = OverrideTexture != null ? (Texture)OverrideTexture : VideoPlayer.ProjectionTexture;
            if (tex == null) return;

            if (_material != null && _material.mainTexture != tex)
                _material.mainTexture = tex;

            // Head-lock: sit a fixed distance in front of the camera, matching its rotation.
            // A Unity Quad's normal faces -Z, so aligning rotation with the camera makes the
            // textured face point back at the viewer, upright and un-mirrored.
            var camT = cam.transform;
            transform.position = camT.position + camT.forward * Distance
                                 + camT.right * OffsetX + camT.up * OffsetY;
            transform.rotation = camT.rotation;

            var aspect = tex.height > 0 ? (float)tex.width / tex.height : 16f / 9f;
            var height = FillView
                ? 2f * Distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * SizeMultiplier
                : AbsoluteHeight * SizeMultiplier;
            transform.localScale = new Vector3(height * aspect, height, 1f);
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
