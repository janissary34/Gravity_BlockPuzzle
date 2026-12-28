using GravityPuzzle.Config;
using GravityPuzzle.Gameplay.Meta;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GravityPuzzle.Presentation.Views
{
    /// <summary>
    /// Shows one toy solid: one finger turns it, two zoom, and left alone it turns by itself.
    /// Its own camera draws the toy into a texture, and only while a toy is shown.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ToyTurntable : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IDragHandler, IScrollHandler
    {
        private const int NoPointer = int.MinValue;
        // A stall must not fling the toy around.
        private const float LongestTick = .1f;

        [SerializeField] private ToyShopConfig config;
        [Tooltip("Draws into the texture on the stage. Looks along its own forward axis at the toy.")]
        [SerializeField] private Camera toyCamera;
        [SerializeField] private MeshFilter toy;

        private Mesh mesh;
        private int firstPointer = NoPointer;
        private int secondPointer = NoPointer;
        private Vector2 firstPosition;
        private Vector2 secondPosition;
        private Vector2 dragged;
        private Vector2 velocity;
        private float yaw;
        private float pitch;
        private float zoom;
        private float fittingDistance;
        private float idleTime;

        public float Yaw => yaw;
        public float Zoom => zoom;

        private void Awake()
        {
            mesh = new Mesh { name = "Toy On Turntable" };
            toy.sharedMesh = mesh;
        }

        private void OnEnable()
        {
            toyCamera.enabled = true;
            toy.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            firstPointer = secondPointer = NoPointer;
            if (toyCamera != null)
            {
                toyCamera.enabled = false;
                // Drawn again from the first frame on; until then it only takes memory.
                toyCamera.targetTexture.Release();
            }

            if (toy != null)
                toy.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            Destroy(mesh);
        }

        public void Show(ToyVoxels voxels)
        {
            ToyMeshBuilder.Fill(mesh, voxels);
            float halfToy = Mathf.Atan(Mathf.Tan(toyCamera.fieldOfView * .5f * Mathf.Deg2Rad) * config.HeightFill);
            fittingDistance = mesh.bounds.extents.magnitude / Mathf.Sin(halfToy);
            yaw = config.StartYaw;
            pitch = config.StartPitch;
            zoom = 1f;
            velocity = dragged = Vector2.zero;
            idleTime = config.IdleSpinDelay;
            ApplyPose();
        }

        private void Update()
        {
            float passed = Mathf.Min(Time.unscaledDeltaTime, LongestTick);
            if (passed <= 0f)
                return;

            if (firstPointer != NoPointer)
            {
                // Smoothed, because a finger does not report in every frame.
                velocity = Vector2.Lerp(velocity, dragged / passed, .5f);
                dragged = Vector2.zero;
                idleTime = 0f;
            }
            else
            {
                Turn(velocity * passed);
                velocity *= Mathf.Exp(-passed / config.FlickFade);
                idleTime += passed;
                if (idleTime >= config.IdleSpinDelay)
                    yaw += config.IdleSpin * passed;
            }

            ApplyPose();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (firstPointer == NoPointer)
            {
                firstPointer = eventData.pointerId;
                firstPosition = eventData.position;
                velocity = dragged = Vector2.zero;
            }
            else if (secondPointer == NoPointer)
            {
                secondPointer = eventData.pointerId;
                secondPosition = eventData.position;
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == firstPointer)
            {
                // The other finger goes on turning.
                firstPointer = secondPointer;
                firstPosition = secondPosition;
                secondPointer = NoPointer;
            }
            else if (eventData.pointerId == secondPointer)
            {
                secondPointer = NoPointer;
            }
        }

        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            eventData.useDragThreshold = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            bool isFirst = eventData.pointerId == firstPointer;
            if (!isFirst && eventData.pointerId != secondPointer)
                return;

            Vector2 firstBefore = firstPosition;
            Vector2 secondBefore = secondPosition;
            if (isFirst)
                firstPosition = eventData.position;
            else
                secondPosition = eventData.position;

            if (secondPointer == NoPointer)
            {
                Vector2 degrees = (firstPosition - firstBefore) * (config.DegreesPerScreenWidth / Screen.width);
                dragged += degrees;
                Turn(degrees);
                return;
            }

            float before = Vector2.Distance(firstBefore, secondBefore);
            if (before > 1f)
                SetZoom(zoom * Vector2.Distance(firstPosition, secondPosition) / before);
        }

        public void OnScroll(PointerEventData eventData)
        {
            SetZoom(zoom * (1f + Mathf.Sign(eventData.scrollDelta.y) * config.WheelZoom));
        }

        private void Turn(Vector2 degrees)
        {
            yaw -= degrees.x;
            pitch = Mathf.Clamp(pitch - degrees.y, config.LowestPitch, config.HighestPitch);
        }

        private void SetZoom(float value)
        {
            zoom = Mathf.Clamp(value, config.SmallestZoom, config.LargestZoom);
        }

        private void ApplyPose()
        {
            yaw = Mathf.Repeat(yaw, 360f);
            Transform view = toyCamera.transform;
            // The front of a toy faces the camera, which looks from negative Z.
            toy.transform.rotation = view.rotation * Quaternion.Euler(-pitch, 0f, 0f) * Quaternion.Euler(0f, yaw, 0f);
            toy.transform.position = view.position + view.forward * (fittingDistance / zoom);
            toyCamera.farClipPlane = fittingDistance * 2f / config.SmallestZoom;
        }
    }
}
