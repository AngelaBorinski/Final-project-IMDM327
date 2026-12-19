using System;
using UnityEngine;

namespace FocusBubble
{
    /// <summary>Something a knob adjusts with the thumbstick.</summary>
    public interface IAdjustable
    {
        void Adjust(Vector2 stick, float dt);
    }

    public enum PointableKind
    {
        /// <summary>Clicked with A / X, or by pressing and releasing grip / trigger on it.</summary>
        Button,
        /// <summary>A volume knob: A / X toggles adjusting; holding grip / trigger adjusts while held.</summary>
        Knob,
        /// <summary>The background of a movable menu, or the desk companion: hold grip / trigger and use the thumbstick to move it.</summary>
        Grab,
    }

    /// <summary>
    /// Something the user can point at with a controller (or the mouse in the Editor).
    /// Draws a rounded outline: faint while pointed at, bright while active (held, being adjusted or just clicked).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class Pointable : MonoBehaviour
    {
        public static Sprite OutlineSprite;
        public static readonly Color HoverColor = new Color(0.55f, 0.85f, 1f, 0.45f);
        public static readonly Color ActiveColor = new Color(0.55f, 0.9f, 1f, 1f);

        // World size of one outline-sprite unit: keeps corners the same size on big and small targets.
        const float OutlineUnit = 0.02f;

        public PointableKind kind = PointableKind.Button;
        public bool interactable = true;
        /// <summary>If set, holding grip / trigger here and moving the thumbstick moves this (the side menu or the desk companion).</summary>
        [NonSerialized] public IMovable menu;
        [Tooltip("For volume knobs.")]
        public VolumeSlider slider;
        /// <summary>For other knobs (the desk boundary ring): gets the whole thumbstick while adjusting.</summary>
        [NonSerialized] public IAdjustable adjustable;
        [Tooltip("Off for things that draw their own highlight (the boundary ring).")]
        public bool showOutline = true;
        [Tooltip("Gap between the target and its outline, in metres.")]
        public float outlinePadding = 0.004f;
        public int outlineSortingOrder = 50;
        public SpriteMaskInteraction outlineMask = SpriteMaskInteraction.None;
        [Tooltip("Multiplies the outline's opacity, so it can fade with its menu.")]
        [Range(0f, 1f)] public float fade = 1f;

        public event Action Clicked;
        /// <summary>A knob stopped being adjusted (A / X pressed again, or grip / trigger released).</summary>
        public event Action AdjustEnded;

        public bool IsActive => activeCount > 0 || flash > 0f;
        /// <summary>True while a pointer is on this (this frame or the last).</summary>
        public bool IsHovered => hoverFrame >= Time.frameCount - 1 && CanPoint;
        public bool CanPoint => interactable && isActiveAndEnabled && box != null && box.enabled && fade > 0.5f;

        BoxCollider box;
        SpriteRenderer outline;
        int hoverFrame = -1;
        int activeCount;
        float flash;

        void Awake() => box = GetComponent<BoxCollider>();

        public BoxCollider Box => box != null ? box : (box = GetComponent<BoxCollider>());

        public void MarkHovered() => hoverFrame = Time.frameCount;
        public void SetActive(bool on) => activeCount = Mathf.Max(0, activeCount + (on ? 1 : -1));
        public void ClearActive() => activeCount = 0;
        public void Flash() => flash = 0.25f;
        public void Click() => Clicked?.Invoke();
        public void EndAdjust() => AdjustEnded?.Invoke();

        /// <summary>Feeds the thumbstick to whatever this knob adjusts.</summary>
        public void Adjust(Vector2 stick, float dt)
        {
            if (slider != null) slider.Adjust(stick.x, dt);
            adjustable?.Adjust(stick, dt);
        }

        void LateUpdate()
        {
            if (flash > 0f) flash -= Time.unscaledDeltaTime;
            bool hovered = hoverFrame >= Time.frameCount - 1 && CanPoint;
            bool show = showOutline && (IsActive || hovered) && OutlineSprite != null && fade > 0.01f && isActiveAndEnabled;

            if (!show)
            {
                if (outline != null && outline.enabled) outline.enabled = false;
                return;
            }
            if (outline == null) CreateOutline();

            outline.enabled = true;
            Color c = IsActive ? ActiveColor : HoverColor;
            c.a *= fade;
            outline.color = c;
            outline.sortingOrder = outlineSortingOrder;
            outline.maskInteraction = outlineMask;
            FitOutline();
        }

        void CreateOutline()
        {
            var go = new GameObject("Highlight");
            go.transform.SetParent(transform, false);
            outline = go.AddComponent<SpriteRenderer>();
            outline.sprite = OutlineSprite;
            outline.drawMode = SpriteDrawMode.Sliced;
        }

        void FitOutline()
        {
            BoxCollider b = Box;
            Vector3 ls = transform.lossyScale;
            float sx = Mathf.Max(Mathf.Abs(ls.x), 1e-6f), sy = Mathf.Max(Mathf.Abs(ls.y), 1e-6f), sz = Mathf.Max(Mathf.Abs(ls.z), 1e-6f);
            Transform t = outline.transform;
            t.localPosition = new Vector3(b.center.x, b.center.y, b.center.z - 0.002f / sz);
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(OutlineUnit / sx, OutlineUnit / sy, 1f);
            float w = b.size.x * sx + 2f * outlinePadding;
            float h = b.size.y * sy + 2f * outlinePadding;
            outline.size = new Vector2(w / OutlineUnit, h / OutlineUnit);
        }
    }
}
