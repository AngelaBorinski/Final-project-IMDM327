using UnityEngine;

namespace FocusBubble
{
    /// <summary>
    /// The volume slider from the Figma design: a track with mute / loud icons and a knob.
    /// Laid out in Figma pixels (983 x 130); scale the object to size it.
    /// Point at the knob and press A / X to start adjusting (press again to stop), or hold
    /// grip / trigger on it to adjust while held. Thumbstick right = louder, left = quieter.
    /// </summary>
    public class VolumeSlider : MonoBehaviour
    {
        public SoundtrackManager manager;
        [Tooltip("Volume change per second with the thumbstick pushed all the way.")]
        public float adjustSpeed = 0.5f;

        // Knob travel measured from the Figma volume low / high frames.
        const float KnobMinCenter = 153.5f, KnobMaxCenter = 828.5f, KnobWidth = 41f, KnobTop = 19.5f;
        public const float ArtWidth = 983f, ArtHeight = 130f;

        SpriteRenderer baseRenderer, knobRenderer;
        Transform knob;
        public Pointable Knob { get; private set; }

        public void Build(Sprite baseSprite, Sprite knobSprite, int sortingOrder, SpriteMaskInteraction mask, FocusMenu menu)
        {
            if (manager == null) manager = SoundtrackManager.Instance;

            var b = new GameObject("Track");
            b.transform.SetParent(transform, false);
            baseRenderer = b.AddComponent<SpriteRenderer>();
            baseRenderer.sprite = baseSprite;
            baseRenderer.sortingOrder = sortingOrder;
            baseRenderer.maskInteraction = mask;

            var k = new GameObject("Volume Knob");
            k.transform.SetParent(transform, false);
            knob = k.transform;
            knobRenderer = k.AddComponent<SpriteRenderer>();
            knobRenderer.sprite = knobSprite;
            knobRenderer.sortingOrder = sortingOrder + 1;
            knobRenderer.maskInteraction = mask;

            var box = k.AddComponent<BoxCollider>();
            // A generous hit area around the thin knob makes it easier to point at.
            box.center = new Vector3(KnobWidth / 2f, -44f, 0f);
            box.size = new Vector3(KnobWidth + 60f, 130f, 8f);
            Knob = k.AddComponent<Pointable>();
            Knob.kind = PointableKind.Knob;
            Knob.slider = this;
            Knob.menu = menu;
            Knob.outlineSortingOrder = sortingOrder + 2;
            Knob.outlineMask = mask;
            UpdateKnob();
        }

        /// <summary>Called by the pointer while this slider is being adjusted.</summary>
        public void Adjust(float stickX, float deltaTime)
        {
            if (manager == null || Mathf.Abs(stickX) < 0.15f) return;
            manager.SetVolume(manager.volume + stickX * adjustSpeed * deltaTime);
        }

        public void SetAlpha(float alpha)
        {
            if (baseRenderer == null) return;
            var c = new Color(1f, 1f, 1f, alpha);
            baseRenderer.color = c;
            knobRenderer.color = c;
            Knob.fade = alpha;
        }

        public void SetInteractable(bool on)
        {
            if (Knob == null) return;
            Knob.Box.enabled = on;
        }

        void LateUpdate() => UpdateKnob();

        void UpdateKnob()
        {
            if (knob == null || manager == null) return;
            float center = Mathf.Lerp(KnobMinCenter, KnobMaxCenter, manager.volume);
            knob.localPosition = new Vector3(center - KnobWidth / 2f, -KnobTop, -1f);
        }
    }
}
