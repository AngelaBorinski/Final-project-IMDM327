using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace FocusBubble
{
    /// <summary>
    /// Onboarding: a curved row of soundtrack cards, a volume slider and a "Start focusing" button
    /// in front of the user when the app opens.
    /// Browse with either thumbstick, or point at a side card and click it.
    /// Pointing at any card plays its soundtrack as a preview.
    /// Choose by clicking the middle card or "Start focusing".
    /// Clicking = A / X, or press and release grip / trigger (see XRPointerInput).
    /// </summary>
    public class SoundtrackCarousel : MonoBehaviour
    {
        public SoundtrackManager manager;
        public Sprite titleBanner;
        public Sprite startButton;
        public Sprite sliderBase;
        public Sprite sliderKnob;

        [Header("Layout (metres / degrees)")]
        public float distance = 1.0f;
        [Tooltip("Height of the middle card relative to the user's eyes.")]
        public float heightOffset = -0.05f;
        public float cardHeight = 0.30f;
        public float spacing = 0.26f;
        [Range(0.3f, 1f)] public float sideScale = 0.72f;
        public float sideDepth = 0.07f;
        public float sideAngle = 20f;
        public float bannerWidth = 0.55f;
        public float sliderWidth = 0.30f;
        public float startButtonWidth = 0.17f;
        public float animSpeed = 10f;

        [Header("Behaviour")]
        [Tooltip("On: show onboarding at every launch (handy while testing and demoing). " +
                 "Off: show it only the first time; later launches go straight to the room with the saved soundtrack.")]
        public bool showEveryLaunch = true;
        [Tooltip("Play the middle card's soundtrack while browsing.")]
        public bool previewOnFocus = true;

        public UnityEvent<int> onConfirmed = new UnityEvent<int>();

        public const string OnboardingDoneKey = "FocusBubble.OnboardingDone";

        public int FocusedIndex { get; private set; }
        public bool IsOpen { get; private set; }
        /// <summary>True once onboarding has finished (or was skipped) this session.</summary>
        public bool HasFinished { get; private set; }

        readonly List<Transform> cards = new List<Transform>();
        readonly List<SpriteRenderer> renderers = new List<SpriteRenderer>();
        readonly List<Pointable> pointables = new List<Pointable>();
        Transform cardsRoot;
        Transform head;
        VolumeSlider slider;
        float animIndex;
        float openAmount;
        int pulseIndex = -1;
        float pulse;
        bool stickArmed = true;

        void Start()
        {
            if (manager == null) manager = SoundtrackManager.Instance;
            if (manager == null)
            {
                Debug.LogError("[Onboarding] No SoundtrackManager in the scene.");
                enabled = false;
                return;
            }
            Build();

            bool firstTime = PlayerPrefs.GetInt(OnboardingDoneKey, 0) == 0;
            if (showEveryLaunch || firstTime)
            {
                Open(SoundtrackManager.HasSavedChoice ? SoundtrackManager.SavedChoice : 0);
            }
            else
            {
                manager.Play(SoundtrackManager.SavedChoice);
                cardsRoot.gameObject.SetActive(false);
                HasFinished = true;
            }
        }

        public void Open(int focusIndex = 0)
        {
            FocusedIndex = Mathf.Clamp(focusIndex, 0, cards.Count - 1);
            animIndex = FocusedIndex;
            openAmount = 0f;
            IsOpen = true;
            cardsRoot.gameObject.SetActive(true);
            StartCoroutine(PlaceWhenTracked());
            if (previewOnFocus) manager.Preview(FocusedIndex);
        }

        public void Focus(int index)
        {
            index = Mathf.Clamp(index, 0, cards.Count - 1);
            if (index == FocusedIndex) return;
            FocusedIndex = index;
            if (previewOnFocus) manager.Preview(index);
        }

        public void Step(int direction) => Focus(FocusedIndex + direction);

        public void Confirm()
        {
            if (!IsOpen) return;
            pulseIndex = FocusedIndex;
            pulse = 1f;
            manager.Play(FocusedIndex, save: true);
            PlayerPrefs.SetInt(OnboardingDoneKey, 1);
            PlayerPrefs.Save();
            onConfirmed.Invoke(FocusedIndex);
            StartCoroutine(CloseAfter(0.35f));
        }

        void Build()
        {
            cardsRoot = new GameObject("Onboarding Content").transform;
            cardsRoot.SetParent(transform, false);

            for (int i = 0; i < manager.options.Length; i++)
            {
                int index = i;
                SoundtrackOption option = manager.options[i];
                var go = new GameObject($"Card {i} - {option.displayName}");
                go.transform.SetParent(cardsRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = option.card;

                var box = go.AddComponent<BoxCollider>();
                if (option.card != null)
                {
                    box.center = option.card.bounds.center;
                    box.size = new Vector3(option.card.bounds.size.x, option.card.bounds.size.y, 0.05f);
                }
                var p = go.AddComponent<Pointable>();
                p.kind = PointableKind.Button;
                p.Clicked += () => { if (index == FocusedIndex) Confirm(); else Focus(index); };

                cards.Add(go.transform);
                renderers.Add(sr);
                pointables.Add(p);
            }

            if (titleBanner != null)
            {
                var banner = new GameObject("Title Banner");
                banner.transform.SetParent(cardsRoot, false);
                var sr = banner.AddComponent<SpriteRenderer>();
                sr.sprite = titleBanner;
                sr.sortingOrder = 20;
                Vector3 b = titleBanner.bounds.size;
                float s = bannerWidth / b.x;
                banner.transform.localScale = Vector3.one * s;
                banner.transform.localPosition = new Vector3(0f, cardHeight * 0.5f + 0.04f + b.y * s * 0.5f, 0f);
            }

            // Volume slider under the middle card (Figma pixels, top-left pivot)
            if (sliderBase != null && sliderKnob != null)
            {
                var so = new GameObject("Volume Slider");
                so.transform.SetParent(cardsRoot, false);
                float s = sliderWidth / VolumeSlider.ArtWidth;
                so.transform.localScale = Vector3.one * s;
                so.transform.localPosition = new Vector3(-sliderWidth / 2f, -cardHeight * 0.5f - 0.035f, 0f);
                slider = so.AddComponent<VolumeSlider>();
                slider.manager = manager;
                slider.Build(sliderBase, sliderKnob, 30, SpriteMaskInteraction.None, null);
            }

            if (startButton != null)
            {
                var go = new GameObject("Start Button");
                go.transform.SetParent(cardsRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = startButton;
                sr.sortingOrder = 30;
                float s = startButtonWidth / startButton.bounds.size.x;
                go.transform.localScale = Vector3.one * s;
                float sliderH = VolumeSlider.ArtHeight * sliderWidth / VolumeSlider.ArtWidth;
                go.transform.localPosition = new Vector3(0f, -cardHeight * 0.5f - 0.035f - sliderH - 0.03f - startButton.bounds.size.y * s * 0.5f, 0f);
                var box = go.AddComponent<BoxCollider>();
                box.center = startButton.bounds.center;
                box.size = new Vector3(startButton.bounds.size.x, startButton.bounds.size.y, 0.05f);
                var p = go.AddComponent<Pointable>();
                p.kind = PointableKind.Button;
                p.outlineSortingOrder = 40;
                p.Clicked += Confirm;
            }
        }

        IEnumerator PlaceWhenTracked()
        {
            // The headset pose can read as zero for the first frames, so wait for real tracking.
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
            {
                FindHead();
                if (head != null && head.position.sqrMagnitude > 0.0001f) break;
                yield return null;
            }
            PlaceInFront();
        }

        void PlaceInFront()
        {
            FindHead();
            if (head == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();
            transform.SetPositionAndRotation(
                head.position + forward * distance + Vector3.up * heightOffset,
                Quaternion.LookRotation(forward, Vector3.up));
        }

        void FindHead()
        {
            if (head != null) return;
            if (Camera.main != null) { head = Camera.main.transform; return; }
            var rig = FindFirstObjectByType<OVRCameraRig>();
            if (rig != null) head = rig.centerEyeAnchor;
        }

        IEnumerator CloseAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            IsOpen = false;
            HasFinished = true;
        }

        void Update()
        {
            if (cardsRoot == null) return;

            if (IsOpen)
            {
                // Browse with a thumbstick that isn't busy adjusting volume or moving the menu.
                float x = XRPointerInput.Instance != null ? XRPointerInput.Instance.FreeStickX : 0f;
                if (stickArmed && Mathf.Abs(x) > 0.7f) { Step(x > 0f ? 1 : -1); stickArmed = false; }
                else if (Mathf.Abs(x) < 0.3f) stickArmed = true;
                UpdateHoverPreview();
            }

            float k = 1f - Mathf.Exp(-animSpeed * Time.unscaledDeltaTime);
            animIndex = Mathf.Lerp(animIndex, FocusedIndex, k);
            openAmount = Mathf.MoveTowards(openAmount, IsOpen ? 1f : 0f, Time.unscaledDeltaTime * 4f);
            pulse = Mathf.MoveTowards(pulse, 0f, Time.unscaledDeltaTime * 3f);

            if (!IsOpen && openAmount <= 0f)
            {
                if (cardsRoot.gameObject.activeSelf) cardsRoot.gameObject.SetActive(false);
                return;
            }
            cardsRoot.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, openAmount);
            for (int i = 0; i < cards.Count; i++) LayoutCard(i);
        }

        const float HoverDelay = 0.12f, LeaveDelay = 0.35f;
        float hoverTime, leaveTime;
        int lastHovered = -1;

        /// <summary>Pointing at any card plays its soundtrack; pointing away goes back to the middle card's.</summary>
        void UpdateHoverPreview()
        {
            if (!previewOnFocus) return;
            int hovered = -1;
            for (int i = 0; i < pointables.Count; i++)
                if (cards[i].gameObject.activeSelf && pointables[i].IsHovered) { hovered = i; break; }

            float dt = Time.unscaledDeltaTime;
            if (hovered >= 0)
            {
                if (hovered != lastHovered) hoverTime = 0f;
                hoverTime += dt; leaveTime = 0f;
                if (hoverTime > HoverDelay && manager.CurrentIndex != hovered) manager.Preview(hovered);
            }
            else
            {
                hoverTime = 0f; leaveTime += dt;
                if (leaveTime > LeaveDelay && manager.CurrentIndex != FocusedIndex) manager.Preview(FocusedIndex);
            }
            lastHovered = hovered;
        }

        void LayoutCard(int i)
        {
            Sprite sprite = renderers[i].sprite;
            float baseScale = sprite != null ? cardHeight / sprite.bounds.size.y : 1f;
            float offset = i - animIndex;
            float away = Mathf.Clamp01(Mathf.Abs(offset));
            float scale = Mathf.Lerp(1f, sideScale, away);
            if (i == pulseIndex) scale *= 1f + 0.12f * Mathf.Sin(pulse * Mathf.PI);

            Transform t = cards[i];
            t.localPosition = new Vector3(offset * spacing, 0f, Mathf.Abs(offset) * sideDepth);
            t.localRotation = Quaternion.Euler(0f, offset * sideAngle, 0f);
            t.localScale = Vector3.one * baseScale * scale;

            bool visible = Mathf.Abs(offset) < 2.6f;
            if (t.gameObject.activeSelf != visible) t.gameObject.SetActive(visible);

            float shade = Mathf.Lerp(1f, 0.6f, away);
            renderers[i].color = new Color(shade, shade, shade, 1f);
            renderers[i].sortingOrder = 10 - Mathf.RoundToInt(Mathf.Abs(offset) * 3f);
            pointables[i].outlineSortingOrder = renderers[i].sortingOrder + 1;
            pointables[i].interactable = IsOpen;
        }
    }
}
