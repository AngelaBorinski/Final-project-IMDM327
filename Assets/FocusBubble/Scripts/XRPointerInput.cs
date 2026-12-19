using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FocusBubble
{
    /// <summary>
    /// Pointing and clicking for Focus Bubble, with several ways to do each thing:
    ///  - Click (cards, arrows, tabs, menu button): point + A / X, or point + press and release grip / trigger.
    ///  - Volume knob: point + A / X to start adjusting, thumbstick left / right, A / X again to stop;
    ///    or point + hold grip / trigger, thumbstick left / right, release to stop.
    ///  - Move the side menu: point at it, hold grip / trigger (the menu lights up) and use the thumbstick;
    ///    release to drop it. Nothing else ever moves the menu.
    ///  - Desk boundary ring: point at it + A / X, thumbstick up / down moves it out / in, A / X again sets it
    ///    (or hold grip / trigger, thumbstick, release).
    ///  - Move the desk companion the same way: point at it, hold grip / trigger, thumbstick left / right
    ///    slides it sideways, up / down pushes it away / pulls it closer.
    /// Editor without a headset: the mouse points; left mouse = grip / trigger, E = A / X,
    /// arrow keys or WASD = thumbstick.
    /// </summary>
    public class XRPointerInput : MonoBehaviour
    {
        public static XRPointerInput Instance { get; private set; }

        public Sprite outlineSprite;
        public SoundtrackCarousel onboarding;
        public float maxDistance = 5f;
        public float laserWidth = 0.003f;
        public Color laserIdle = new Color(1f, 1f, 1f, 0.35f);
        public Color laserActive = new Color(0.55f, 0.9f, 1f, 0.9f);
        [Tooltip("Log what each click's ray hits (for troubleshooting).")]
        public bool debugLog = false;
        [Tooltip("How far the thumbstick must move while holding a menu button before it starts moving the menu.")]
        public float moveThreshold = 0.5f;

        class Hand
        {
            public string name;
            public bool isMouse;
            public OVRInput.Controller controller;
            public LineRenderer laser;
            public bool wasHolding;
            public Pointable held;          // pressed with grip / trigger
            public Pointable stickyKnob;    // knob toggled on with A / X
            public bool moving;
            public bool Busy => held != null || stickyKnob != null || moving;
        }

        readonly List<Hand> hands = new List<Hand>();
        OVRCameraRig rig;
        Material laserMaterial;
#if ENABLE_INPUT_SYSTEM
        InputAction mouseClick;   // an action catches clicks that press and release within one frame
#endif

        /// <summary>Thumbstick X from hands that aren't holding anything (used to browse the onboarding cards).</summary>
        public float FreeStickX { get; private set; }

        void Awake()
        {
            Instance = this;
            Pointable.OutlineSprite = outlineSprite;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
#if ENABLE_INPUT_SYSTEM
            mouseClick?.Disable();
            mouseClick?.Dispose();
#endif
        }

        void Start()
        {
            rig = FindFirstObjectByType<OVRCameraRig>();
#if ENABLE_INPUT_SYSTEM
            mouseClick = new InputAction("Focus Bubble Click", InputActionType.Button, "<Mouse>/leftButton");
            mouseClick.Enable();
#endif

            // Borrow the default sprite material (always included in builds) for the lasers.
            var tmp = new GameObject("tmp");
            laserMaterial = tmp.AddComponent<SpriteRenderer>().sharedMaterial;
            Destroy(tmp);

            hands.Add(MakeHand("Left", false, OVRInput.Controller.LTouch));
            hands.Add(MakeHand("Right", false, OVRInput.Controller.RTouch));
            hands.Add(MakeHand("Mouse", true, OVRInput.Controller.None));
        }

        Hand MakeHand(string name, bool isMouse, OVRInput.Controller controller)
        {
            var go = new GameObject(name + " Laser");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.widthMultiplier = laserWidth;
            lr.numCapVertices = 4;
            lr.sharedMaterial = laserMaterial;
            lr.enabled = false;
            return new Hand { name = name, isMouse = isMouse, controller = controller, laser = lr };
        }

        public Vector3 HeadPosition
        {
            get
            {
                if (Camera.main != null) return Camera.main.transform.position;
                if (rig != null) return rig.centerEyeAnchor.position;
                return Vector3.zero;
            }
        }

        void Update()
        {
            bool xr = XRSettings.isDeviceActive && rig != null;
            float dt = Time.unscaledDeltaTime;
            float free = 0f;

            foreach (Hand h in hands)
            {
                bool usable = h.isMouse ? !xr : xr;
                if (!usable)
                {
                    h.laser.enabled = false;
                    Release(h);
                    continue;
                }
                if (!Read(h, out Ray ray, out bool face, out bool holding, out Vector2 stick)) continue;
                bool holdDown = holding && !h.wasHolding;
                h.wasHolding = holding;

                Pointable hit = Cast(ray, out Vector3 end);
                if (hit != null) hit.MarkHovered();
                if (debugLog && (face || holdDown)) LogHits(h, ray, hit);

                Step(h, hit, face, holdDown, holding, stick, dt);
                if (!h.Busy) free += stick.x;

                if (!h.isMouse)
                {
                    bool onboardingOpen = onboarding != null && onboarding.IsOpen;
                    h.laser.enabled = onboardingOpen || hit != null || h.Busy;
                    Color c = h.Busy || holding ? laserActive : laserIdle;
                    h.laser.startColor = c;
                    h.laser.endColor = new Color(c.r, c.g, c.b, 0f);
                    h.laser.SetPosition(0, ray.origin);
                    h.laser.SetPosition(1, end);
                }
            }
            FreeStickX = Mathf.Clamp(free, -1f, 1f);
        }

        void Step(Hand h, Pointable hit, bool face, bool holdDown, bool holding, Vector2 stick, float dt)
        {
            // 1) A knob toggled on with A / X: thumbstick adjusts, A / X again stops.
            if (h.stickyKnob != null)
            {
                h.stickyKnob.Adjust(stick, dt);
                if (face || !h.stickyKnob.CanPoint)
                {
                    Pointable k = h.stickyKnob;
                    k.SetActive(false);
                    h.stickyKnob = null;
                    k.EndAdjust();
                }
                return;
            }

            // 2) Something held with grip / trigger.
            if (h.held != null)
            {
                Pointable p = h.held;
                if (p.kind == PointableKind.Knob)
                {
                    p.Adjust(stick, dt);
                }
                else if (p.menu != null)
                {
                    if (!h.moving && stick.magnitude > moveThreshold)
                    {
                        // Holding a menu button and pushing the thumbstick turns into moving the menu.
                        h.moving = true;
                        if (p.kind != PointableKind.Grab) p.SetActive(false);
                        p.menu.SetMoving(true);
                    }
                    if (h.moving) p.menu.Move(stick, dt, HeadPosition);
                }

                if (!holding)
                {
                    if (h.moving)
                    {
                        p.menu.SetMoving(false);
                        h.moving = false;
                        if (p.kind == PointableKind.Grab) { } // nothing else to do
                    }
                    else
                    {
                        if (p.kind == PointableKind.Button && hit == p && p.CanPoint) p.Click();
                        p.SetActive(false);
                        if (p.kind == PointableKind.Knob) p.EndAdjust();
                    }
                    h.held = null;
                }
                return;
            }

            // 3) Idle: start an interaction.
            if (hit == null) return;
            if (face)
            {
                if (hit.kind == PointableKind.Knob)
                {
                    h.stickyKnob = hit;
                    hit.SetActive(true);
                }
                else if (hit.kind == PointableKind.Button)
                {
                    hit.Flash();
                    hit.Click();
                }
            }
            else if (holdDown)
            {
                h.held = hit;
                if (hit.kind == PointableKind.Grab && hit.menu != null)
                {
                    h.moving = true;
                    hit.menu.SetMoving(true);
                }
                else
                {
                    hit.SetActive(true);
                }
            }
        }

        void Release(Hand h)
        {
            if (h.stickyKnob != null) { h.stickyKnob.SetActive(false); h.stickyKnob = null; }
            if (h.held != null)
            {
                if (h.moving && h.held.menu != null) h.held.menu.SetMoving(false);
                else h.held.SetActive(false);
                h.held = null;
            }
            h.moving = false;
            h.wasHolding = false;
        }

        bool Read(Hand h, out Ray ray, out bool face, out bool holding, out Vector2 stick)
        {
            ray = default; face = false; holding = false; stick = Vector2.zero;
            if (!h.isMouse)
            {
                Transform anchor = h.controller == OVRInput.Controller.LTouch ? rig.leftHandAnchor : rig.rightHandAnchor;
                if (anchor == null) return false;
                ray = new Ray(anchor.position, anchor.forward);
                face = OVRInput.GetDown(OVRInput.Button.One, h.controller);   // A (right) / X (left)
                holding = OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, h.controller)
                       || OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, h.controller);
                stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, h.controller);
                return true;
            }

            Camera cam = Camera.main;
            if (cam == null && rig != null) cam = rig.centerEyeAnchor.GetComponent<Camera>();
            if (cam == null) return false;
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;
            if (mouse == null) return false;
            ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            // A quick click (pressed and released within one frame) acts like A / X;
            // holding the button down acts like holding grip / trigger.
            bool quickClick = mouseClick != null && mouseClick.WasPressedThisFrame() && !mouseClick.IsPressed();
            holding = mouseClick != null ? mouseClick.IsPressed() : mouse.leftButton.isPressed;
            face = quickClick;
            if (kb != null)
            {
                face |= kb.eKey.wasPressedThisFrame;
                float x = (kb.rightArrowKey.isPressed || kb.dKey.isPressed ? 1f : 0f) - (kb.leftArrowKey.isPressed || kb.aKey.isPressed ? 1f : 0f);
                float y = (kb.upArrowKey.isPressed || kb.wKey.isPressed ? 1f : 0f) - (kb.downArrowKey.isPressed || kb.sKey.isPressed ? 1f : 0f);
                stick = new Vector2(x, y);
            }
#else
            ray = cam.ScreenPointToRay(Input.mousePosition);
            holding = Input.GetMouseButton(0);
            face = Input.GetKeyDown(KeyCode.E);
            stick = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
            return true;
        }

        void LogHits(Hand h, Ray ray, Pointable chosen)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"[Pointer] {h.name} ray {ray.origin} dir {ray.direction} chose {(chosen != null ? chosen.name : "nothing")}; hits: ");
            foreach (RaycastHit hit in Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                var p = hit.collider.GetComponent<Pointable>();
                sb.Append($"{hit.collider.name} d={hit.distance:F3} canPoint={(p != null ? p.CanPoint.ToString() : "no pointable")}; ");
            }
            Debug.Log(sb.ToString());
        }

        Pointable Cast(Ray ray, out Vector3 end)
        {
            end = ray.origin + ray.direction * maxDistance;
            Pointable best = null;
            float bestDistance = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                var p = hit.collider.GetComponent<Pointable>();
                if (p == null || !p.CanPoint) continue;
                // Buttons and knobs win over the menu background behind them.
                float d = hit.distance + (p.kind == PointableKind.Grab ? 0.05f : 0f);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = p;
                end = hit.point;
            }
            return best;
        }
    }
}
