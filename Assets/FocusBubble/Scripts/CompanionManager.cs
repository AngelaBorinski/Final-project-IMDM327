using System;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace FocusBubble
{
    /// <summary>Something the pointer can move: hold grip / trigger on it and use the thumbstick.</summary>
    public interface IMovable
    {
        void SetMoving(bool on);
        void Move(Vector2 stick, float dt, Vector3 head);
    }

    [Serializable]
    public class CompanionOption
    {
        public string displayName;
        public Sprite card;
        [Tooltip("The plushy model. Leave empty for \"no companion\".")]
        public GameObject prefab;
    }

    /// <summary>
    /// The desk companion (body double): a plushy that sits on the desk a little to the user's right,
    /// facing them. Chosen from the Companion tab of the side menu; the choice is saved between sessions.
    ///
    /// Placement: on a table from the room scan (MRUK) when the scene has one, otherwise at a typical
    /// seated desk height in front of the user. Either way the user can move it: point at it, hold grip /
    /// trigger and use the thumbstick (left / right, forward / back). Changing companions keeps that spot.
    /// </summary>
    public class CompanionManager : MonoBehaviour, IMovable
    {
        public const string PrefKey = "FocusBubble.Companion";
        public static CompanionManager Instance { get; private set; }

        public CompanionOption[] options = new CompanionOption[0];
        [Tooltip("Waits for onboarding to finish before the companion appears.")]
        public SoundtrackCarousel onboarding;

        [Header("Materials (fallback if a model shows up pink)")]
        public Material toyMaterial;
        public Material glossyMaterial;

        [Header("Placement")]
        [Tooltip("Height of the plushy in metres.")]
        public float companionHeight = 0.17f;
        [Tooltip("How far in front of the user (metres, along the desk).")]
        public float forward = 0.45f;
        [Tooltip("How far to the user's right (metres).")]
        public float right = 0.22f;
        [Tooltip("Without a scanned table: desk surface height below the user's eyes (metres).")]
        public float deskBelowEyes = 0.45f;
        [Tooltip("Extra turn if the model doesn't face you (degrees).")]
        public float modelYaw = 0f;
        [Tooltip("Metres per second when moving the companion with the thumbstick.")]
        public float moveSpeed = 0.3f;
        public float popSeconds = 0.3f;

        public int CommittedIndex { get; private set; }
        public int CurrentIndex { get; private set; } = -1;
        public event Action<int> CompanionChanged;

        /// <summary>Height of the desk surface the companion sits on (estimated until it has been placed).</summary>
        public float DeskHeight => spot != null ? spot.position.y : Head().y - deskBelowEyes;

        Transform spot;            // where the companion sits; faces the user
        BoxCollider spotBox;
        Pointable handle;
        GameObject current;
        float pop = 1f;
        bool started;
        MRUKAnchor table;

        void Awake()
        {
            Instance = this;
            CommittedIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, Mathf.Max(0, options.Length - 1));
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ---------- public API ----------

        /// <summary>Makes this the companion (saved). 0 = no companion.</summary>
        public void Choose(int index)
        {
            CommittedIndex = Mathf.Clamp(index, 0, options.Length - 1);
            PlayerPrefs.SetInt(PrefKey, CommittedIndex);
            PlayerPrefs.Save();
            Show(CommittedIndex);
        }

        /// <summary>Shows a companion on the desk without saving it (while pointing at its card).</summary>
        public void Preview(int index) => Show(index);

        public void RevertToCommitted() => Show(CommittedIndex);

        public void SetMoving(bool on)
        {
            if (handle == null) return;
            if (on) handle.SetActive(true); else handle.ClearActive();
        }

        /// <summary>Thumbstick x slides it left / right, y pushes it away / pulls it closer.</summary>
        public void Move(Vector2 stick, float dt, Vector3 head)
        {
            if (spot == null) return;
            Vector3 toSpot = spot.position - head; toSpot.y = 0f;
            Vector3 fwd = toSpot.sqrMagnitude > 0.0001f ? toSpot.normalized : Vector3.forward;
            Transform cam = Camera.main != null ? Camera.main.transform : null;
            if (cam != null)
            {
                Vector3 look = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
                if (look.sqrMagnitude > 0.0001f) fwd = look.normalized;
            }
            Vector3 rightDir = Vector3.Cross(Vector3.up, fwd);
            Vector3 delta = Vector3.zero;
            if (Mathf.Abs(stick.x) > 0.2f) delta += rightDir * stick.x * moveSpeed * dt;
            if (Mathf.Abs(stick.y) > 0.2f) delta += fwd * stick.y * moveSpeed * dt;
            Vector3 p = spot.position + delta;

            // Don't let it come closer than 20 cm or wander off beyond arm's reach.
            Vector3 flat = p - head; flat.y = 0f;
            float d = flat.magnitude;
            if (d < 0.2f || d > 1.2f) p = head + flat.normalized * Mathf.Clamp(d, 0.2f, 1.2f) + Vector3.up * (p.y - head.y);

            SetSpot(OnTable(p), head);
        }

        // ---------- placement ----------

        void Update()
        {
            if (!started)
            {
                if (onboarding != null && !onboarding.HasFinished) return;
                started = true;
                CreateSpot();
                Show(CommittedIndex);
            }

            if (current != null && pop < 1f)
            {
                pop = Mathf.MoveTowards(pop, 1f, Time.unscaledDeltaTime / Mathf.Max(0.01f, popSeconds));
                float t = pop, s = 1f + 0.15f * Mathf.Sin(t * Mathf.PI) * (1f - t);   // little bounce
                current.transform.localScale = Vector3.one * Mathf.Max(0.001f, Ease(t) * s) * baseScale;
            }
        }

        void CreateSpot()
        {
            spot = new GameObject("Companion Spot").transform;
            spot.SetParent(transform, false);
            spotBox = spot.gameObject.AddComponent<BoxCollider>();
            spotBox.enabled = false;
            handle = spot.gameObject.AddComponent<Pointable>();
            handle.kind = PointableKind.Grab;
            handle.menu = this;
            handle.outlinePadding = 0.015f;
            handle.outlineSortingOrder = 50;

            Vector3 head = Head();
            Transform cam = Camera.main != null ? Camera.main.transform : null;
            Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up) : Vector3.forward;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 rightDir = Vector3.Cross(Vector3.up, fwd);
            Vector3 wanted = head + fwd * forward + rightDir * right + Vector3.down * deskBelowEyes;

            table = FindTable(head);
            SetSpot(OnTable(wanted), head);
        }

        void SetSpot(Vector3 position, Vector3 head)
        {
            Vector3 toUser = head - position; toUser.y = 0f;
            Quaternion facing = toUser.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(toUser.normalized, Vector3.up) : spot.rotation;
            spot.SetPositionAndRotation(position, facing);
        }

        /// <summary>Snaps a point onto the scanned table's top (if there is one), keeping it inside the edges.</summary>
        Vector3 OnTable(Vector3 p)
        {
            if (table == null) return p;
            Transform t = table.transform;
            Vector3 local = t.InverseTransformPoint(p);
            if (table.PlaneRect.HasValue)
            {
                Rect r = table.PlaneRect.Value;
                const float margin = 0.08f;
                local.x = Mathf.Clamp(local.x, r.xMin + margin, Mathf.Max(r.xMin + margin, r.xMax - margin));
                local.y = Mathf.Clamp(local.y, r.yMin + margin, Mathf.Max(r.yMin + margin, r.yMax - margin));
            }
            local.z = 0f;   // the plane's surface
            return t.TransformPoint(local);
        }

        /// <summary>The scanned table nearest the user, if the scene has MR Utility Kit and a room scan.</summary>
        static MRUKAnchor FindTable(Vector3 head)
        {
            if (MRUK.Instance == null) return null;
            MRUKRoom room = MRUK.Instance.GetCurrentRoom();
            if (room == null) return null;
            MRUKAnchor best = null;
            float bestDist = float.MaxValue;
            foreach (MRUKAnchor a in room.Anchors)
            {
                if (a == null || !a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE) || !a.PlaneRect.HasValue) continue;
                float d = Vector3.Distance(a.transform.position, head);
                if (d < bestDist) { bestDist = d; best = a; }
            }
            return best;
        }

        // ---------- showing a companion ----------

        float baseScale = 1f;

        void Show(int index)
        {
            if (spot == null) return;   // not placed yet: Update shows the committed one
            index = Mathf.Clamp(index, 0, options.Length - 1);
            if (index == CurrentIndex) return;
            CurrentIndex = index;

            if (current != null) Destroy(current);
            current = null;
            spotBox.enabled = false;
            if (handle != null) handle.ClearActive();

            GameObject prefab = options.Length > 0 ? options[index].prefab : null;
            if (prefab != null)
            {
                current = Instantiate(prefab, spot);
                current.name = options[index].displayName;
                foreach (var c in current.GetComponentsInChildren<Collider>()) Destroy(c);
                foreach (var rb in current.GetComponentsInChildren<Rigidbody>()) Destroy(rb);
                FixMaterials(current);

                // Face the user, sit on the desk and be companionHeight tall.
                Transform ct = current.transform;
                ct.localPosition = Vector3.zero;
                ct.localRotation = Quaternion.Euler(0f, modelYaw, 0f);
                ct.localScale = Vector3.one;
                Bounds b = LocalBounds(current, spot);
                baseScale = b.size.y > 0.0001f ? companionHeight / b.size.y : 1f;
                ct.localScale = Vector3.one * baseScale;
                ct.localPosition = new Vector3(-b.center.x * baseScale, -b.min.y * baseScale, -b.center.z * baseScale);

                // Something to point at, for moving it
                spotBox.center = new Vector3(0f, b.size.y * baseScale / 2f, 0f);
                spotBox.size = new Vector3(b.size.x, b.size.y, b.size.z) * baseScale;
                spotBox.enabled = true;

                pop = 0f;
                ct.localScale = Vector3.one * 0.001f;
            }
            CompanionChanged?.Invoke(index);
        }

        /// <summary>Gives any material that can't render (the pink "error" shader) the plushy materials.</summary>
        void FixMaterials(GameObject go)
        {
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    bool broken = m == null || m.shader == null || !m.shader.isSupported
                                  || m.shader.name == "Hidden/InternalErrorShader";
                    if (!broken) continue;
                    bool glossy = m != null && m.name.IndexOf("Glossy", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (m == null) glossy = i == 1;   // the models list the body first, then the glossy eyes / nose
                    Material fix = glossy ? glossyMaterial : toyMaterial;
                    if (fix != null) { mats[i] = fix; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static Bounds LocalBounds(GameObject go, Transform space)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            bool any = false;
            Bounds result = new Bounds();
            var corners = new List<Vector3>(8);
            foreach (Renderer r in renderers)
            {
                Bounds wb = r.bounds;
                corners.Clear();
                for (int i = 0; i < 8; i++)
                {
                    corners.Add(wb.center + Vector3.Scale(wb.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                }
                foreach (Vector3 c in corners)
                {
                    Vector3 l = space.InverseTransformPoint(c);
                    if (!any) { result = new Bounds(l, Vector3.zero); any = true; }
                    else result.Encapsulate(l);
                }
            }
            return any ? result : new Bounds(Vector3.up * 0.5f, Vector3.one);
        }

        static Vector3 Head()
        {
            if (XRPointerInput.Instance != null) return XRPointerInput.Instance.HeadPosition;
            return Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        }

        static float Ease(float t) => 1f - (1f - t) * (1f - t);
    }
}
