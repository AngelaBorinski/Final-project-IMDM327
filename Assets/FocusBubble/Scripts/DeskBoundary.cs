using System.Collections.Generic;
using UnityEngine;

namespace FocusBubble
{
    /// <summary>
    /// The focus bubble itself. After onboarding, a light teal ring appears around the user at desk height.
    /// Point at it and press A / X (it brightens), push the thumbstick up / down to move it farther out or
    /// closer in, and press A / X again to set it. A soft panel then fades in along the ring and blocks
    /// out the room beyond the desk space. (Holding grip / trigger on the ring works too: release to set.)
    ///
    /// The panel draws behind all the app's own UI, so the side menu, companion and pointer stay visible
    /// even when the boundary is closer than they are.
    /// </summary>
    public class DeskBoundary : MonoBehaviour, IAdjustable
    {
        public SoundtrackCarousel onboarding;
        [Tooltip("Used for the desk height (the companion's desk spot).")]
        public CompanionManager companions;

        [Header("Ring")]
        public float startRadius = 1.0f;
        public float minRadius = 0.5f;
        public float maxRadius = 3.0f;
        [Tooltip("Metres per second at full thumbstick.")]
        public float adjustSpeed = 0.8f;
        public Color ringColor = new Color(0.55f, 0.95f, 0.9f, 1f);
        public float ringWidth = 0.012f;
        [Tooltip("Seconds after onboarding before the ring appears.")]
        public float appearDelay = 0.8f;
        [Tooltip("Without a companion: desk height below the user's eyes (metres).")]
        public float deskBelowEyes = 0.45f;

        [Header("Panel")]
        public Color panelTop = new Color(0.20f, 0.30f, 0.34f, 1f);
        public Color panelMiddle = new Color(0.13f, 0.22f, 0.25f, 1f);
        public Color panelBottom = new Color(0.08f, 0.13f, 0.15f, 1f);
        [Tooltip("How far the panel reaches below the desk (to the floor).")]
        public float panelBelowDesk = 1.3f;
        [Tooltip("How far the panel reaches above the user's eyes; a ceiling closes the top.")]
        public float panelAboveEyes = 1.2f;
        public float fadeSeconds = 1.2f;
        [Tooltip("Depth-occlusion material (FocusPanelOcclusion). Set up by Focus Bubble > Depth Occlusion > Set Up. " +
                 "Keeps real hands and objects inside the ring visible. Falls back to the plain panel if empty.")]
        public Material occlusionMaterial;
        [Tooltip("Backup for the Depth API: the wall also fades around your tracked hands / controllers.")]
        public bool handCutout = true;
        [Tooltip("Size of the see-through area around each hand (metres).")]
        public float handCutoutRadius = 0.16f;

        [Header("Hint")]
        public bool showHint = true;

        public enum Stage { Waiting, ChoosingBoundary, PanelUp }
        public Stage Current { get; private set; } = Stage.Waiting;
        public float Radius { get; private set; }

        const int Segments = 96, TargetCount = 24;

        Transform ringRoot;
        LineRenderer ring;
        readonly List<Pointable> targets = new List<Pointable>();
        TextMesh hint;
        MeshRenderer panelRenderer;
        Mesh panelMesh;
        Color[] panelBaseColors;
        Color[] panelColors;
        Material spriteMaterial;
        float waitTime, pop, fade, ringFade = 1f;

        static readonly int HandLId = Shader.PropertyToID("_FB_HandL");
        static readonly int HandRId = Shader.PropertyToID("_FB_HandR");
        OVRCameraRig rig;

        void Start()
        {
            if (companions == null) companions = CompanionManager.Instance;
            rig = FindFirstObjectByType<OVRCameraRig>();
            Shader.SetGlobalVector(HandLId, Vector4.zero);
            Shader.SetGlobalVector(HandRId, Vector4.zero);
            // The default sprite material is always in builds, draws both sides and uses vertex colours.
            var tmp = new GameObject("tmp");
            spriteMaterial = tmp.AddComponent<SpriteRenderer>().sharedMaterial;
            Destroy(tmp);
        }

        // ---------- public API ----------

        /// <summary>Shows the ring again so the user can choose a new boundary (the panel goes away).</summary>
        public void ChooseAgain()
        {
            if (Current == Stage.Waiting) return;
            if (panelRenderer != null) panelRenderer.gameObject.SetActive(false);
            fade = 0f;
            ShowRing();
        }

        /// <summary>Thumbstick up moves the ring out, down brings it closer.</summary>
        public void Adjust(Vector2 stick, float dt)
        {
            if (Current != Stage.ChoosingBoundary || Mathf.Abs(stick.y) < 0.15f) return;
            SetRadius(Radius + stick.y * adjustSpeed * dt);
        }

        // ---------- per frame ----------

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            switch (Current)
            {
                case Stage.Waiting:
                    if (onboarding != null && !onboarding.HasFinished) return;
                    waitTime += dt;
                    if (waitTime >= appearDelay) ShowRing();
                    break;

                case Stage.ChoosingBoundary:
                    pop = Mathf.MoveTowards(pop, 1f, dt / 0.4f);
                    ringFade = Mathf.MoveTowards(ringFade, 1f, dt / 0.3f);
                    UpdateRingLook();
                    break;

                case Stage.PanelUp:
                    UpdateHandCutout();
                    if (ringRoot != null && ringRoot.gameObject.activeSelf)
                    {
                        ringFade = Mathf.MoveTowards(ringFade, 0f, dt / 0.4f);
                        UpdateRingLook();
                        if (ringFade <= 0f) ringRoot.gameObject.SetActive(false);
                    }
                    if (fade < 1f)
                    {
                        fade = Mathf.MoveTowards(fade, 1f, dt / Mathf.Max(0.01f, fadeSeconds));
                        SetPanelAlpha(Mathf.SmoothStep(0f, 1f, fade));
                    }
                    break;
            }
        }

        // ---------- ring ----------

        void ShowRing()
        {
            Vector3 head = Head();
            float deskY = companions != null ? companions.DeskHeight : head.y - deskBelowEyes;

            if (ringRoot == null) BuildRing();
            ringRoot.position = new Vector3(head.x, deskY, head.z);
            ringRoot.rotation = Quaternion.identity;
            ringRoot.gameObject.SetActive(true);
            SetRadius(Radius > 0f ? Radius : startRadius);
            pop = 0f;
            ringFade = 1f;
            Current = Stage.ChoosingBoundary;

            if (showHint)
            {
                if (hint == null) BuildHint();
                Transform cam = Camera.main != null ? Camera.main.transform : null;
                Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up) : Vector3.forward;
                if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
                fwd.Normalize();
                hint.transform.position = head + fwd * 0.9f + Vector3.down * 0.12f;
                hint.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                hint.gameObject.SetActive(true);
            }
            UpdateRingLook();
        }

        void BuildRing()
        {
            ringRoot = new GameObject("Boundary Ring").transform;
            ringRoot.SetParent(transform, false);

            ring = ringRoot.gameObject.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.positionCount = Segments;
            ring.widthMultiplier = ringWidth;
            ring.alignment = LineAlignment.View;
            ring.numCornerVertices = 2;
            ring.sharedMaterial = spriteMaterial;

            // Invisible targets along the ring so it can be pointed at anywhere around you.
            for (int i = 0; i < TargetCount; i++)
            {
                var go = new GameObject($"Ring Target {i}");
                go.transform.SetParent(ringRoot, false);
                go.AddComponent<BoxCollider>();
                var p = go.AddComponent<Pointable>();
                p.kind = PointableKind.Knob;
                p.adjustable = this;
                p.showOutline = false;
                p.AdjustEnded += SetBoundary;
                targets.Add(p);
            }
        }

        void SetRadius(float r)
        {
            Radius = Mathf.Clamp(r, minRadius, maxRadius);
            for (int i = 0; i < Segments; i++)
            {
                float a = i * Mathf.PI * 2f / Segments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * Radius, 0f, Mathf.Sin(a) * Radius));
            }
            float chord = 2f * Mathf.PI * Radius / TargetCount;
            for (int i = 0; i < targets.Count; i++)
            {
                float a = i * Mathf.PI * 2f / TargetCount;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Transform t = targets[i].transform;
                t.localPosition = dir * Radius;
                t.localRotation = Quaternion.LookRotation(dir, Vector3.up);   // local z points outward
                BoxCollider box = targets[i].Box;
                box.center = Vector3.zero;
                box.size = new Vector3(chord * 1.05f, 0.06f, 0.18f);
            }
        }

        void UpdateRingLook()
        {
            bool active = false, hovered = false;
            foreach (Pointable p in targets) { active |= p.IsActive; hovered |= p.IsHovered; }

            float width = ringWidth * (active ? 2.2f : hovered ? 1.6f : 1f);
            float alpha = active ? 1f : hovered ? 0.95f : 0.55f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);   // gentle pulse until selected
            Color c = active ? Color.Lerp(ringColor, Color.white, 0.3f) : ringColor;
            c.a *= alpha * ringFade;
            ring.startColor = ring.endColor = c;
            ring.widthMultiplier = width * Ease(pop);
            ringRoot.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, Ease(pop));

            if (hint != null && hint.gameObject.activeSelf)
            {
                hint.text = active
                    ? "Thumbstick up / down: move the ring out / in\nA / X again to set your focus space"
                    : "Point at the teal ring and press A / X\nto mark out your desk space";
                hint.color = new Color(1f, 1f, 1f, 0.9f * ringFade);
            }
        }

        // ---------- panel ----------

        void SetBoundary()
        {
            if (Current != Stage.ChoosingBoundary) return;
            Current = Stage.PanelUp;
            foreach (Pointable p in targets) p.ClearActive();
            if (hint != null) hint.gameObject.SetActive(false);

            BuildPanel(ringRoot.position, Radius, Head().y);
            fade = 0f;
            SetPanelAlpha(0f);
            Debug.Log($"[DeskBoundary] Focus space set: radius {Radius:F2} m");
        }

        void BuildPanel(Vector3 centre, float radius, float eyeY)
        {
            if (panelRenderer == null)
            {
                var go = new GameObject("Focus Panel");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = panelMesh = new Mesh { name = "Focus Panel" };
                panelRenderer = go.AddComponent<MeshRenderer>();
                // With depth occlusion the panel only paints where the room is farther away than the wall,
                // so hands and objects inside the ring show through. Without it, the plain panel is used.
                Material mat = occlusionMaterial != null
                    ? new Material(occlusionMaterial)
                    : new Material(spriteMaterial);
                mat.name = "Focus Panel";
                mat.renderQueue = 1000;   // drawn before the app's UI, so the side menu and companion stay in front
                panelRenderer.sharedMaterial = mat;
                panelRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                panelRenderer.receiveShadows = false;
            }
            panelRenderer.gameObject.SetActive(true);
            panelRenderer.transform.position = centre;

            float bottom = -panelBelowDesk;                  // relative to the desk
            float top = eyeY - centre.y + panelAboveEyes;
            // Rows of the wall: floor, desk, eye level, top (colour stops)
            float[] rowY = { bottom, 0f, eyeY - centre.y, top };
            Color[] rowC = { panelBottom, panelMiddle, Color.Lerp(panelMiddle, panelTop, 0.5f), panelTop };

            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            int cols1 = Segments + 1;
            for (int row = 0; row < rowY.Length; row++)
            {
                for (int i = 0; i <= Segments; i++)
                {
                    float a = i * Mathf.PI * 2f / Segments;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, rowY[row], Mathf.Sin(a) * radius));
                    cols.Add(rowC[row]);
                }
            }
            for (int row = 0; row < rowY.Length - 1; row++)
            {
                for (int i = 0; i < Segments; i++)
                {
                    int a = row * cols1 + i, b = a + 1, c = a + cols1, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }
            // Ceiling
            int centreIndex = verts.Count;
            verts.Add(new Vector3(0f, top, 0f));
            cols.Add(panelTop);
            int topRow = (rowY.Length - 1) * cols1;
            for (int i = 0; i < Segments; i++)
            {
                tris.Add(centreIndex); tris.Add(topRow + i); tris.Add(topRow + i + 1);
            }

            panelMesh.Clear();
            panelMesh.SetVertices(verts);
            panelMesh.SetColors(cols);
            panelMesh.SetTriangles(tris, 0);
            panelMesh.RecalculateBounds();
            panelBaseColors = cols.ToArray();
            panelColors = new Color[panelBaseColors.Length];
        }

        void SetPanelAlpha(float a)
        {
            if (panelMesh == null || panelBaseColors == null) return;
            for (int i = 0; i < panelBaseColors.Length; i++)
            {
                Color c = panelBaseColors[i];
                c.a *= a;
                panelColors[i] = c;
            }
            panelMesh.colors = panelColors;
        }

        // ---------- hand cutout (backup for the Depth API) ----------

        void UpdateHandCutout()
        {
            if (rig == null) rig = FindFirstObjectByType<OVRCameraRig>();
            bool on = handCutout && rig != null && occlusionMaterial != null;
            Shader.SetGlobalVector(HandLId, on ? HandVector(rig.leftHandAnchor) : Vector4.zero);
            Shader.SetGlobalVector(HandRId, on ? HandVector(rig.rightHandAnchor) : Vector4.zero);
        }

        Vector4 HandVector(Transform anchor)
        {
            if (anchor == null || !anchor.gameObject.activeInHierarchy) return Vector4.zero;
            Vector3 p = anchor.position;
            // Untracked anchors sit at the rig origin; ignore them
            if (rig != null && (p - rig.trackingSpace.position).sqrMagnitude < 0.0001f) return Vector4.zero;
            return new Vector4(p.x, p.y, p.z, handCutoutRadius);
        }

        void OnDisable()
        {
            Shader.SetGlobalVector(HandLId, Vector4.zero);
            Shader.SetGlobalVector(HandRId, Vector4.zero);
        }

        // ---------- helpers ----------

        void BuildHint()
        {
            var go = new GameObject("Boundary Hint");
            go.transform.SetParent(transform, false);
            hint = go.AddComponent<TextMesh>();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hint.font = font;
            hint.fontSize = 64;
            hint.characterSize = 0.007f;
            hint.anchor = TextAnchor.MiddleCenter;
            hint.alignment = TextAlignment.Center;
            hint.color = Color.white;
            if (font != null) go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        static Vector3 Head()
        {
            if (XRPointerInput.Instance != null) return XRPointerInput.Instance.HeadPosition;
            return Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        }

        static float Ease(float t) => 1f - (1f - t) * (1f - t);
    }
}
