using UnityEngine;
using UnityEngine.XR;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FocusBubble
{
    /// <summary>
    /// Lets the user point at soundtrack cards (in the carousel or the side menu) with a Quest
    /// controller and pull the trigger to pick one. With no headset running (Play mode in the
    /// Editor), the mouse works instead.
    /// While the carousel is open the laser is always visible; afterwards it only appears while
    /// the controller is pointed at the side menu, so it doesn't distract during work.
    /// </summary>
    public class CarouselPointer : MonoBehaviour
    {
        public SoundtrackCarousel carousel;
        public SoundtrackSidebar sidebar;
        public float maxDistance = 4f;
        public float laserWidth = 0.003f;
        public Color laserColor = new Color(1f, 1f, 1f, 0.55f);

        OVRCameraRig rig;
        Transform activeHand;
        LineRenderer laser;
        ISoundtrackPicker lastPicker;

        void Start()
        {
            rig = FindFirstObjectByType<OVRCameraRig>();
            if (rig != null) activeHand = rig.rightHandAnchor;

            laser = gameObject.AddComponent<LineRenderer>();
            laser.positionCount = 2;
            laser.useWorldSpace = true;
            laser.widthMultiplier = laserWidth;
            laser.startColor = laserColor;
            laser.endColor = new Color(laserColor.r, laserColor.g, laserColor.b, 0f);
            laser.numCapVertices = 4;
            laser.enabled = false;
        }

        bool AnyActive =>
            (carousel != null && carousel.AcceptsInput) || (sidebar != null && sidebar.AcceptsInput);

        void Update()
        {
            if (!AnyActive)
            {
                laser.enabled = false;
                SetHover(null, -1);
                return;
            }

            // Reuse the cards' sprite material so the laser never renders pink in a build.
            if (laser.sharedMaterial == null && carousel != null && carousel.SpriteMaterial != null)
                laser.sharedMaterial = carousel.SpriteMaterial;

            if (XRSettings.isDeviceActive && rig != null) UpdateController();
            else UpdateMouse();
        }

        void UpdateController()
        {
            // Whichever hand pulls its trigger becomes the pointing hand.
            bool leftPressed = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.LTouch);
            bool rightPressed = OVRInput.GetDown(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
            if (leftPressed) activeHand = rig.leftHandAnchor;
            if (rightPressed) activeHand = rig.rightHandAnchor;
            if (activeHand == null) return;

            var ray = new Ray(activeHand.position, activeHand.forward);
            ISoundtrackPicker picker = Cast(ray, out int index, out Vector3 end);

            bool carouselOpen = carousel != null && carousel.AcceptsInput;
            laser.enabled = carouselOpen || picker != null;
            laser.SetPosition(0, ray.origin);
            laser.SetPosition(1, end);

            SetHover(picker, index);
            if ((leftPressed || rightPressed) && picker != null) picker.Click(index);
        }

        void UpdateMouse()
        {
            laser.enabled = false;
            Camera cam = Camera.main;
            if (cam == null && rig != null) cam = rig.centerEyeAnchor.GetComponent<Camera>();
            if (cam == null) return;
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            bool clicked = mouse.leftButton.wasPressedThisFrame;
#else
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            bool clicked = Input.GetMouseButtonDown(0);
#endif
            ISoundtrackPicker picker = Cast(ray, out int index, out _);
            SetHover(picker, index);
            if (clicked && picker != null) picker.Click(index);
        }

        void SetHover(ISoundtrackPicker picker, int index)
        {
            if (lastPicker != null && lastPicker != picker) lastPicker.SetHover(-1);
            if (picker != null) picker.SetHover(index);
            lastPicker = picker;
        }

        ISoundtrackPicker Cast(Ray ray, out int index, out Vector3 end)
        {
            end = ray.origin + ray.direction * maxDistance;
            index = -1;
            ISoundtrackPicker found = null;
            float best = float.MaxValue;
            foreach (RaycastHit hit in Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                var card = hit.collider.GetComponent<SoundtrackCard>();
                if (card == null || card.picker == null || !card.picker.AcceptsInput || hit.distance >= best) continue;
                best = hit.distance;
                index = card.index;
                found = card.picker;
                end = hit.point;
            }
            return found;
        }
    }
}
