using System.Collections.Generic;
using UnityEngine;

namespace FocusBubble
{
    /// <summary>
    /// A small column of soundtrack tiles beside the user's workspace. It appears once a soundtrack
    /// has been chosen in the carousel. Point at a tile and pull the trigger to switch tracks
    /// (click it with the mouse in the Editor). The playing track is outlined.
    /// </summary>
    public class SoundtrackSidebar : MonoBehaviour, ISoundtrackPicker
    {
        public SoundtrackManager manager;
        public SoundtrackCarousel carousel;
        public Sprite header;
        public Sprite selectionRing;

        [Header("Layout (metres / degrees)")]
        [Tooltip("Put the menu on the user's left (off = right).")]
        public bool leftSide = true;
        [Tooltip("How far to the side of the carousel's centre the menu sits.")]
        public float sideOffset = 0.5f;
        [Tooltip("How much closer to the user than the carousel the menu sits.")]
        public float pullIn = 0.15f;
        public float tileHeight = 0.10f;
        public float gap = 0.015f;
        public float headerWidth = 0.13f;
        [Range(0.3f, 1f)] public float idleShade = 0.7f;
        public float animSpeed = 10f;

        public bool IsShown { get; private set; }
        public bool AcceptsInput => IsShown;

        readonly List<Transform> tiles = new List<Transform>();
        readonly List<SpriteRenderer> renderers = new List<SpriteRenderer>();
        Transform root;
        Transform ring;
        SpriteRenderer ringRenderer;
        int hovered = -1;
        float shown;

        void Start()
        {
            if (manager == null) manager = SoundtrackManager.Instance;
            if (manager == null || carousel == null)
            {
                Debug.LogError("[SoundtrackSidebar] Needs a SoundtrackManager and a SoundtrackCarousel.");
                enabled = false;
                return;
            }
            Build();
            root.gameObject.SetActive(false);
        }

        public void Click(int index)
        {
            if (IsShown) manager.Play(index, save: true);
        }

        public void SetHover(int index) => hovered = index;

        void Build()
        {
            root = new GameObject("Sidebar Tiles").transform;
            root.SetParent(transform, false);

            int count = manager.options.Length;
            float total = count * tileHeight + (count - 1) * gap;
            float top = total * 0.5f - tileHeight * 0.5f;

            if (selectionRing != null)
            {
                var r = new GameObject("Selection Ring");
                r.transform.SetParent(root, false);
                ringRenderer = r.AddComponent<SpriteRenderer>();
                ringRenderer.sprite = selectionRing;
                ringRenderer.sortingOrder = 4;
                ring = r.transform;
            }

            for (int i = 0; i < count; i++)
            {
                SoundtrackOption option = manager.options[i];
                var go = new GameObject($"Tile {i} - {option.displayName}");
                go.transform.SetParent(root, false);
                go.transform.localPosition = new Vector3(0f, top - i * (tileHeight + gap), 0f);

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = option.card;
                sr.sortingOrder = 5;
                if (option.card != null)
                    go.transform.localScale = Vector3.one * (tileHeight / option.card.bounds.size.y);

                var card = go.AddComponent<SoundtrackCard>();
                card.index = i;
                card.picker = this;

                if (option.card != null)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = option.card.bounds.center;
                    box.size = new Vector3(option.card.bounds.size.x, option.card.bounds.size.y,
                                           0.02f * option.card.bounds.size.y / tileHeight);
                }

                tiles.Add(go.transform);
                renderers.Add(sr);
            }

            if (header != null)
            {
                var h = new GameObject("Header");
                h.transform.SetParent(root, false);
                var sr = h.AddComponent<SpriteRenderer>();
                sr.sprite = header;
                sr.sortingOrder = 5;
                Vector3 b = header.bounds.size;
                float s = headerWidth / b.x;
                h.transform.localScale = Vector3.one * s;
                h.transform.localPosition = new Vector3(0f, total * 0.5f + 0.02f + b.y * s * 0.5f, 0f);
            }
        }

        void Update()
        {
            if (root == null) return;

            // Show the menu once the carousel has closed and a choice has been made.
            IsShown = !carousel.IsOpen && carousel.HasBeenPlaced && manager.CurrentIndex >= 0;
            shown = Mathf.MoveTowards(shown, IsShown ? 1f : 0f, Time.unscaledDeltaTime * 3f);
            if (shown <= 0f)
            {
                if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
                hovered = -1;
                return;
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            Place();
            root.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, shown);

            float k = 1f - Mathf.Exp(-animSpeed * Time.unscaledDeltaTime);
            for (int i = 0; i < tiles.Count; i++)
            {
                Sprite sprite = renderers[i].sprite;
                float baseScale = sprite != null ? tileHeight / sprite.bounds.size.y : 1f;
                bool current = i == manager.CurrentIndex;
                float target = (current ? 1.06f : 1f) * (i == hovered ? 1.06f : 1f);
                float now = tiles[i].localScale.x / Mathf.Max(baseScale, 1e-5f);
                tiles[i].localScale = Vector3.one * baseScale * Mathf.Lerp(now, target, k);

                float shade = current || i == hovered ? 1f : idleShade;
                renderers[i].color = new Color(shade, shade, shade, 1f);
            }

            if (ring != null)
            {
                int c = manager.CurrentIndex;
                bool show = c >= 0 && c < tiles.Count;
                ringRenderer.enabled = show;
                if (show)
                {
                    float h = tileHeight * 1.06f * 1.07f;   // a little larger than the tile
                    float s = h / selectionRing.bounds.size.y;
                    ring.localPosition = Vector3.Lerp(ring.localPosition, tiles[c].localPosition + new Vector3(0f, 0f, 0.002f), k);
                    ring.localScale = Vector3.one * s;
                }
            }
        }

        void Place()
        {
            Transform anchor = carousel.transform;
            float side = leftSide ? -1f : 1f;
            Vector3 pos = anchor.position + anchor.right * (side * sideOffset) - anchor.forward * pullIn;

            Vector3 look = Vector3.ProjectOnPlane(pos - carousel.UserPosition, Vector3.up);
            if (look.sqrMagnitude < 0.0001f) look = anchor.forward;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look.normalized, Vector3.up));
        }
    }
}
