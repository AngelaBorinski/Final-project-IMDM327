using System;
using System.Collections.Generic;
using UnityEngine;

namespace FocusBubble
{
    /// <summary>
    /// The side menu from the Figma design. It appears off to the user's right once onboarding is done
    /// and stays put. The only way to move it: point at it, hold grip / trigger and use the thumbstick
    /// (left / right orbits it around you, up / down raises or lowers it).
    ///
    /// Menu button: opens / closes the tabs. Audio tab: unrolls the audio panel (soundtrack cards and
    /// volume slider). Companion tab: unrolls the desk companion cards. One panel is open at a time.
    /// Each panel opens on the current choice. Arrows browse cards (no wrap-around); pointing at a card
    /// previews it (plays that soundtrack / puts that plushy on the desk) and clicking it makes it the
    /// choice. Look away or close the menu without clicking and the chosen one comes back.
    /// Laid out in Figma pixels (menu frame 354 px wide); menuWidth sets its real size.
    /// </summary>
    public class FocusMenu : MonoBehaviour, IMovable
    {
        public SoundtrackManager manager;
        public CompanionManager companions;
        public SoundtrackCarousel onboarding;

        [Header("Art (exported from Figma)")]
        public Sprite buttonClosed;
        public Sprite buttonOpen;
        public Sprite tabAudio, tabPanels, tabCompanion, tabOnline;
        public Sprite arrowLeft, arrowRight;
        public Sprite sliderBase, sliderKnob;
        [Tooltip("Not used any more (the menu no longer rings the playing card).")]
        public Sprite playingRing;
        public Sprite maskSprite;

        [Header("Placement")]
        [Tooltip("Real width of the menu in metres.")]
        public float menuWidth = 0.2f;
        public float distance = 0.75f;
        [Tooltip("Degrees to the right of where the user is looking when the room starts.")]
        public float angleRight = 45f;
        [Tooltip("Height of the menu's top edge relative to the user's eyes.")]
        public float heightOffset = 0.05f;
        [Tooltip("Degrees per second when moving the menu left / right with the thumbstick.")]
        public float orbitSpeed = 45f;
        [Tooltip("Metres per second when moving the menu up / down with the thumbstick.")]
        public float liftSpeed = 0.3f;

        [Header("Animation")]
        public float animSeconds = 0.35f;

        public bool IsOpen { get; private set; }
        public bool AudioOpen => audio != null && audio.open;
        public bool CompanionOpen => companion != null && companion.open;
        public bool IsPlaced { get; private set; }

        // Layout from the Figma frames (pixels, y down)
        const float FrameW = 354f, DropY = 150f, TabH = 114f;
        const float PanelGap = 138f;   // from the top of a tab to the top of its panel
        static readonly float[] TabSlots = { 0f, 171f, 342f, 513f };
        const int AudioSlot = 0, CompanionSlot = 2;

        /// <summary>A panel of cards that unrolls under a tab.</summary>
        class CardPanel
        {
            public string name;
            public int tabSlot;
            public float height, shift;   // visible height; how far the tabs below move down
            public int orderBase;         // sorting orders orderBase .. orderBase + 99 (its own mask range)
            public Transform root;
            public SpriteMask mask;
            public Pointable left, right;
            public SpriteRenderer leftR, rightR;
            public readonly List<(Transform t, SpriteRenderer r, Pointable p)> cards = new List<(Transform, SpriteRenderer, Pointable)>();
            public VolumeSlider slider;
            public bool open;
            public float t;               // 0 rolled up .. 1 unrolled
            public int browseIndex;
            public float browseAnim;
            public float hoverTime, leaveTime;
            public bool previewing;
            // What the cards do
            public Func<int> committed, current;
            public Action<int> preview, choose;
            public Action revert;
        }

        Transform content;
        Pointable menuButton, grab;
        SpriteRenderer btnClosedR, btnOpenR;
        readonly List<(Pointable p, SpriteRenderer r, int slot)> tabs = new List<(Pointable, SpriteRenderer, int)>();
        readonly List<CardPanel> panels = new List<CardPanel>();
        CardPanel audio, companion;
        float openT;

        void Start()
        {
            if (manager == null) manager = SoundtrackManager.Instance;
            if (companions == null) companions = CompanionManager.Instance;
            if (manager == null) { Debug.LogError("[FocusMenu] No SoundtrackManager in the scene."); enabled = false; return; }
            Build();
            content.gameObject.SetActive(false);
        }

        // ---------- public API ----------

        public void ToggleOpen()
        {
            IsOpen = !IsOpen;
            if (!IsOpen) foreach (CardPanel p in panels) p.open = false;
        }

        public void ToggleAudio() => TogglePanel(audio);

        public void ToggleCompanion() => TogglePanel(companion);

        void TogglePanel(CardPanel panel)
        {
            if (!IsOpen || panel == null) return;
            bool open = !panel.open;
            foreach (CardPanel p in panels) p.open = false;   // one panel at a time
            panel.open = open;
            if (open)
            {
                int chosen = panel.committed();
                panel.browseIndex = Mathf.Clamp(chosen, 0, panel.cards.Count - 1);
                panel.browseAnim = panel.browseIndex;   // open straight onto that card, no slide
            }
        }

        /// <summary>Highlights the whole menu while it's being moved.</summary>
        public void SetMoving(bool on)
        {
            if (grab == null) return;
            if (on) grab.SetActive(true); else grab.ClearActive();
        }

        /// <summary>Moves the menu with a thumbstick: x orbits around the user, y raises / lowers.</summary>
        public void Move(Vector2 stick, float dt, Vector3 head)
        {
            Vector3 offset = transform.position - head;
            Vector3 flat = new Vector3(offset.x, 0f, offset.z);
            if (flat.sqrMagnitude < 0.0001f) flat = transform.forward * distance;
            if (Mathf.Abs(stick.x) > 0.2f) flat = Quaternion.Euler(0f, stick.x * orbitSpeed * dt, 0f) * flat;
            float y = transform.position.y + (Mathf.Abs(stick.y) > 0.2f ? stick.y * liftSpeed * dt : 0f);
            transform.SetPositionAndRotation(new Vector3(head.x + flat.x, y, head.z + flat.z),
                Quaternion.LookRotation(flat.normalized, Vector3.up));
        }

        // ---------- building ----------

        void Build()
        {
            content = new GameObject("Menu Content").transform;
            content.SetParent(transform, false);
            float s = menuWidth / FrameW;
            content.localScale = Vector3.one * s;
            content.localPosition = new Vector3(-menuWidth / 2f, 0f, 0f);   // menu centred on this object, top edge at its origin

            // Background you can grab to move the menu (sits just behind everything)
            var g = new GameObject("Menu Grab Area");
            g.transform.SetParent(content, false);
            g.AddComponent<BoxCollider>();
            grab = g.AddComponent<Pointable>();
            grab.kind = PointableKind.Grab;
            grab.menu = this;
            grab.outlinePadding = 0.008f;
            grab.outlineSortingOrder = 90;

            // Menu button (top right), closed and open icons cross-fade
            float bw = buttonClosed != null ? buttonClosed.bounds.size.x : 122f;
            menuButton = MakeItem("Menu Button", buttonClosed, FrameW - bw, 0f, 60, out btnClosedR, content, SpriteMaskInteraction.None);
            btnOpenR = AddSprite("Open Icon", buttonOpen, menuButton.transform, 61, SpriteMaskInteraction.None);
            menuButton.Clicked += ToggleOpen;

            // Tabs (Audio on top so the others slide out from behind it)
            AddTab("Audio Tab", tabAudio, 0, 40).Clicked += ToggleAudio;
            AddTab("Panels Tab", tabPanels, 1, 30).Clicked += () => Debug.Log("[FocusMenu] Panels: coming soon");
            var companionTab = AddTab("Companion Tab", tabCompanion, 2, 30);
            if (companions != null) companionTab.Clicked += ToggleCompanion;
            else companionTab.Clicked += () => Debug.Log("[FocusMenu] Companion: no CompanionManager in the scene");
            AddTab("Online Tab", tabOnline, 3, 30).Clicked += () => Debug.Log("[FocusMenu] Online: coming soon");

            // Audio panel: soundtrack cards + volume slider
            var cardSprites = new List<(string, Sprite)>();
            foreach (SoundtrackOption o in manager.options) cardSprites.Add((o.displayName, o.card));
            audio = BuildPanel("Audio Panel", AudioSlot, 344f, 368f, 100, cardSprites);
            audio.committed = () => manager.CommittedIndex >= 0 ? manager.CommittedIndex : manager.CurrentIndex;
            audio.current = () => manager.CurrentIndex;
            audio.preview = i => manager.Preview(i);
            audio.choose = i => manager.Play(i, save: true);   // this becomes the background soundtrack
            audio.revert = () => manager.RevertToCommitted();

            var so = new GameObject("Volume Slider");
            so.transform.SetParent(audio.root, false);
            so.transform.localPosition = new Vector3(17f, -302f, 0f);
            so.transform.localScale = Vector3.one * (320f / VolumeSlider.ArtWidth);
            audio.slider = so.AddComponent<VolumeSlider>();
            audio.slider.manager = manager;
            audio.slider.Build(sliderBase, sliderKnob, 130, SpriteMaskInteraction.VisibleInsideMask, this);

            // Companion panel: plushy cards
            if (companions != null)
            {
                var companionSprites = new List<(string, Sprite)>();
                foreach (CompanionOption o in companions.options) companionSprites.Add((o.displayName, o.card));
                companion = BuildPanel("Companion Panel", CompanionSlot, 300f, 324f, 200, companionSprites);
                companion.committed = () => companions.CommittedIndex;
                companion.current = () => companions.CurrentIndex;
                companion.preview = i => companions.Preview(i);
                companion.choose = i => companions.Choose(i);
                companion.revert = () => companions.RevertToCommitted();
            }
        }

        Pointable AddTab(string name, Sprite sprite, int slot, int order)
        {
            Pointable p = MakeItem(name, sprite, 0f, DropY, order, out SpriteRenderer r, content, SpriteMaskInteraction.None);
            tabs.Add((p, r, slot));
            return p;
        }

        CardPanel BuildPanel(string name, int tabSlot, float height, float shift, int orderBase, List<(string name, Sprite card)> cardArt)
        {
            var panel = new CardPanel { name = name, tabSlot = tabSlot, height = height, shift = shift, orderBase = orderBase };
            var po = new GameObject(name);
            po.transform.SetParent(content, false);
            panel.root = po.transform;

            // The mask grows downward to "unroll" the panel. Its own sorting range keeps it to this panel's sprites.
            var mo = new GameObject("Unroll Mask");
            mo.transform.SetParent(panel.root, false);
            panel.mask = mo.AddComponent<SpriteMask>();
            panel.mask.sprite = maskSprite;
            panel.mask.isCustomRangeActive = true;
            panel.mask.backSortingOrder = orderBase - 1;
            panel.mask.frontSortingOrder = orderBase + 99;
            var inside = SpriteMaskInteraction.VisibleInsideMask;

            // Arrows: 48 px buttons beside a 230 x 286 card window (from the Figma carousel)
            panel.left = MakeItem("Arrow Left", arrowLeft, 4f, 119f, orderBase + 20, out panel.leftR, panel.root, inside, 48f);
            panel.right = MakeItem("Arrow Right", arrowRight, 302f, 119f, orderBase + 20, out panel.rightR, panel.root, inside, 48f);
            panel.left.Clicked += () => Browse(panel, -1);
            panel.right.Clicked += () => Browse(panel, 1);

            for (int i = 0; i < cardArt.Count; i++)
            {
                int index = i;
                Sprite card = cardArt[i].card;
                var co = new GameObject($"Card {i} - {cardArt[i].name}");
                co.transform.SetParent(panel.root, false);
                var r = co.AddComponent<SpriteRenderer>();
                r.sprite = card;
                r.sortingOrder = orderBase + 10;
                r.maskInteraction = inside;
                var box = co.AddComponent<BoxCollider>();
                if (card != null)
                {
                    box.center = card.bounds.center;
                    box.size = new Vector3(card.bounds.size.x, card.bounds.size.y, 0.1f);
                    co.transform.localScale = Vector3.one * (286f / card.bounds.size.y);
                }
                var p = co.AddComponent<Pointable>();
                p.menu = this;
                p.outlineSortingOrder = orderBase + 13;
                p.outlineMask = inside;
                p.Clicked += () => Choose(panel, index, p);
                panel.cards.Add((co.transform, r, p));
            }

            panel.root.gameObject.SetActive(false);
            panels.Add(panel);
            return panel;
        }

        void Browse(CardPanel panel, int direction)
        {
            panel.browseIndex = Mathf.Clamp(panel.browseIndex + direction, 0, panel.cards.Count - 1);
        }

        /// <summary>A clickable sprite with its top-left corner at (x, y) in Figma pixels.</summary>
        Pointable MakeItem(string name, Sprite sprite, float x, float y, int order, out SpriteRenderer renderer,
                           Transform parent, SpriteMaskInteraction mask, float size = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x, -y, 0f);
            renderer = AddSprite("Art", sprite, go.transform, order, mask);
            Vector2 wh = sprite != null ? (Vector2)sprite.bounds.size : new Vector2(100f, 100f);
            if (size > 0f && sprite != null)
            {
                float k = size / Mathf.Max(wh.x, wh.y);
                renderer.transform.localScale = Vector3.one * k;
                wh *= k;
            }
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(wh.x / 2f, -wh.y / 2f, 0f);
            box.size = new Vector3(wh.x, wh.y, 6f);
            var p = go.AddComponent<Pointable>();
            p.menu = this;
            p.outlineSortingOrder = order + 3;
            p.outlineMask = mask;
            return p;
        }

        SpriteRenderer AddSprite(string name, Sprite sprite, Transform parent, int order, SpriteMaskInteraction mask)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<SpriteRenderer>();
            r.sprite = sprite;
            r.sortingOrder = order;
            r.maskInteraction = mask;
            return r;
        }

        // ---------- per frame ----------

        void Update()
        {
            if (content == null) return;

            if (!IsPlaced)
            {
                if (onboarding != null && !onboarding.HasFinished) return;
                Place();
                content.gameObject.SetActive(true);
                IsPlaced = true;
            }

            float step = Time.unscaledDeltaTime / Mathf.Max(0.01f, animSeconds);
            openT = Mathf.MoveTowards(openT, IsOpen ? 1f : 0f, step);
            foreach (CardPanel panel in panels) panel.t = Mathf.MoveTowards(panel.t, panel.open ? 1f : 0f, step);
            float o = Ease(openT);

            // Menu button icon
            btnClosedR.color = new Color(1f, 1f, 1f, 1f - o);
            btnOpenR.color = new Color(1f, 1f, 1f, o);

            // Tabs slide down from behind the Audio tab; an open panel pushes the tabs below it down.
            foreach (var tab in tabs)
            {
                tab.p.transform.localPosition = new Vector3(0f, -TabY(tab.slot, o), 0f);
                tab.r.color = new Color(1f, 1f, 1f, o);
                tab.p.fade = o;
                tab.p.Box.enabled = openT > 0.95f;
            }

            // Panels unroll under their tabs
            foreach (CardPanel panel in panels)
            {
                bool visible = panel.t > 0.001f && openT > 0.001f;
                if (panel.root.gameObject.activeSelf != visible) panel.root.gameObject.SetActive(visible);
                if (visible)
                {
                    panel.root.localPosition = new Vector3(0f, -(TabY(panel.tabSlot, o) + PanelGap), 0f);
                    LayoutPanel(panel, Ease(panel.t) * o);
                }
                else StopPreview(panel);
            }

            // Grab area covers whatever is showing
            float bottom = Mathf.Lerp(122f, TabY(3, 1f) + TabH, o);
            grab.Box.center = new Vector3(FrameW / 2f, -bottom / 2f, 8f);
            grab.Box.size = new Vector3(FrameW, bottom, 2f);
        }

        /// <summary>Top of a tab, in Figma pixels below the menu's top edge.</summary>
        float TabY(int slot, float open)
        {
            float target = TabSlots[slot];
            foreach (CardPanel panel in panels)
                if (panel.tabSlot < slot) target += panel.shift * Ease(panel.t);
            return DropY + target * open;
        }

        void LayoutPanel(CardPanel panel, float reveal)
        {
            panel.mask.transform.localScale = new Vector3(FrameW, Mathf.Max(0.01f, panel.height * reveal), 1f);
            bool ready = panel.t > 0.95f && openT > 0.95f;
            float dt = Time.unscaledDeltaTime;

            panel.browseAnim = Mathf.Lerp(panel.browseAnim, panel.browseIndex, 1f - Mathf.Exp(-12f * dt));
            for (int i = 0; i < panel.cards.Count; i++)
            {
                var card = panel.cards[i];
                float off = i - panel.browseAnim;
                float a = Mathf.Clamp01(1f - Mathf.Abs(off) * 1.5f);
                card.t.localPosition = new Vector3(177f + off * 60f, -143f, -0.5f);
                card.r.color = new Color(1f, 1f, 1f, a);
                card.p.fade = a;
                card.p.Box.enabled = ready && i == panel.browseIndex;
            }

            bool canLeft = panel.browseIndex > 0, canRight = panel.browseIndex < panel.cards.Count - 1;
            panel.leftR.color = new Color(1f, 1f, 1f, canLeft ? 1f : 0.25f);
            panel.rightR.color = new Color(1f, 1f, 1f, canRight ? 1f : 0.25f);
            panel.left.Box.enabled = ready && canLeft;
            panel.right.Box.enabled = ready && canRight;
            if (panel.slider != null) panel.slider.SetInteractable(ready);

            // Pointing at the card previews it; looking away goes back to the chosen one.
            bool hovering = ready && panel.cards.Count > 0 && panel.cards[panel.browseIndex].p.IsHovered;
            if (hovering)
            {
                panel.hoverTime += dt; panel.leaveTime = 0f;
                if (panel.hoverTime > HoverDelay && panel.current() != panel.browseIndex)
                {
                    panel.preview(panel.browseIndex);
                    panel.previewing = true;
                }
            }
            else
            {
                panel.hoverTime = 0f; panel.leaveTime += dt;
                if (panel.leaveTime > LeaveDelay) StopPreview(panel);
            }
        }

        const float HoverDelay = 0.12f, LeaveDelay = 0.35f;

        void Choose(CardPanel panel, int index, Pointable card)
        {
            card.Flash();
            panel.choose(index);
            panel.previewing = false;
        }

        void StopPreview(CardPanel panel)
        {
            if (!panel.previewing) return;
            panel.previewing = false;
            if (panel.current() != panel.committed()) panel.revert();
        }

        void Place()
        {
            Vector3 head = XRPointerInput.Instance != null ? XRPointerInput.Instance.HeadPosition
                         : Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            Transform cam = Camera.main != null ? Camera.main.transform : null;
            Vector3 forward = cam != null ? Vector3.ProjectOnPlane(cam.forward, Vector3.up) : Vector3.forward;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 dir = Quaternion.Euler(0f, angleRight, 0f) * forward;
            transform.SetPositionAndRotation(head + dir * distance + Vector3.up * heightOffset,
                Quaternion.LookRotation(dir, Vector3.up));
        }

        static float Ease(float t) => 1f - (1f - t) * (1f - t);   // ease-out, like the Figma prototype
    }
}
