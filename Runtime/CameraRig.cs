using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    /// <summary>
    /// How the room camera is posed. The defaults give a tilted, narrow-FOV "diorama" view; a flat top-down or side-on
    /// game sets pitch and distance to suit.
    /// </summary>
    [Serializable]
    public class CameraRigSettings
    {
        /// <summary>
        /// How far the camera looks down, in degrees, on the XZ plane.
        /// </summary>
        public float Pitch = 52f;
        /// <summary>
        /// The pitch in side-view rooms: 90 looks straight down.
        /// </summary>
        public float SideViewPitch = 90f;
        /// <summary>
        /// The vertical field of view of a perspective camera, in degrees. A narrow one flattens the view.
        /// </summary>
        public float Fov = 24f;
        /// <summary>
        /// How far the camera stands from the room's centre.
        /// </summary>
        public float Distance = 30f;
        /// <summary>
        /// How long a slide to the next room takes, in seconds. 0 or less snaps.
        /// </summary>
        public float SlideTime = 0.35f;
        /// <summary>
        /// The camera's near clip plane.
        /// </summary>
        public float NearClip = 1f;
        /// <summary>
        /// The camera's far clip plane.
        /// </summary>
        public float FarClip = 80f;
        /// <summary>
        /// The colour the camera clears to around the rooms.
        /// </summary>
        public Color Background = new Color(0.16f, 0.18f, 0.24f);

        /// <summary>
        /// An orthographic camera, usually for 2D games. OrthographicSize is half the view's height in world units; 0
        /// fits a whole room of RoomGrid.Current in view, refitted on every room entered so a new window shape is
        /// picked up.
        /// </summary>
        public bool Orthographic;
        /// <summary>
        /// With Orthographic: half the view's height in world units; 0 fits a whole room.
        /// </summary>
        public float OrthographicSize;
    }

    /// <summary>
    /// Camera that frames one room and slides to the next, like a screen scroll. Rendering extras (post-processing,
    /// depth of field) are the game's job: configure them on the camera after Create. On the XZ plane it looks down at
    /// Pitch (SideViewPitch in side-view rooms); on the XY plane it faces the room head-on along +Z with north up.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        /// <summary>
        /// How the camera is posed (set by Create).
        /// </summary>
        public CameraRigSettings Settings { get; private set; } = new CameraRigSettings();

        /// <summary>
        /// How long a slide takes (Settings.SlideTime).
        /// </summary>
        public float SlideTime => Settings.SlideTime;
        /// <summary>
        /// The XZ pitch (Settings.Pitch).
        /// </summary>
        public float Pitch => Settings.Pitch;
        /// <summary>
        /// The distance from the focus (Settings.Distance).
        /// </summary>
        public float Distance => Settings.Distance;
        /// <summary>
        /// Whether the camera is posed for a side-view room.
        /// </summary>
        public bool SideView { get; private set; }
        /// <summary>
        /// The point the camera frames: the room it is looking at, or sliding to.
        /// </summary>
        public Vector3 Focus { get; private set; }
        /// <summary>
        /// True while a slide is under way.
        /// </summary>
        public bool Sliding => t < 1f;

        Vector3 from, to;
        Quaternion fromRot = Quaternion.identity, toRot = Quaternion.identity;
        float t = 1f;
        Camera cam;

        /// <summary>
        /// Sets the camera up (projection, clip planes, background) and adds a rig to it. Without settings, the diorama
        /// defaults.
        /// </summary>
        public static CameraRig Create(Camera cam, CameraRigSettings settings = null)
        {
            settings ??= new CameraRigSettings();
            cam.orthographic = settings.Orthographic;
            if (settings.Orthographic) cam.orthographicSize = settings.OrthographicSize > 0f ? settings.OrthographicSize : FitSize(cam.aspect);
            else cam.fieldOfView = settings.Fov;
            cam.nearClipPlane = settings.NearClip;
            cam.farClipPlane = settings.FarClip;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = settings.Background;
            var rig = cam.gameObject.AddComponent<CameraRig>();
            rig.Settings = settings;
            rig.cam = cam;
            cam.transform.rotation = rig.PoseFor(Vector3.zero, false).rot;
            rig.fromRot = rig.toRot = cam.transform.rotation;
            return rig;
        }

        /// <summary>
        /// The orthographic size that fits a whole room of RoomGrid.Current in a view of this aspect (width / height).
        /// </summary>
        public static float FitSize(float aspect)
        {
            var grid = RoomGrid.Current;
            return Mathf.Max(grid.RoomDepth / 2f, grid.RoomWidth / 2f / Mathf.Max(aspect, 0.01f));
        }

        /// <summary>
        /// Frames a room at once, with no slide (refitting an orthographic size of 0).
        /// </summary>
        public void Snap(Vector3 focus, bool sideView = false)
        {
            Refit();
            Focus = focus;
            SideView = sideView;
            (to, toRot) = PoseFor(focus, sideView);
            fromRot = toRot;
            t = 1f;
            transform.SetPositionAndRotation(to, toRot);
        }

        /// <summary>
        /// With a SlideTime of zero or less, this snaps.
        /// </summary>
        public void SlideTo(Vector3 focus, bool sideView = false)
        {
            if (Settings.SlideTime <= 0f)
            {
                Snap(focus, sideView);
                return;
            }

            Refit();
            Focus = focus;
            SideView = sideView;
            from = transform.position;
            fromRot = transform.rotation;
            (to, toRot) = PoseFor(focus, sideView);
            t = 0f;
        }

        void LateUpdate() => Advance(Time.deltaTime);

        /// <summary>
        /// Moves a slide on by dt seconds. LateUpdate does this every frame; disable the component to drive it
        /// yourself.
        /// </summary>
        public void Advance(float dt)
        {
            if (t >= 1f)
            {
                return;
            }

            t = Mathf.Min(1f, t + dt / Settings.SlideTime);
            float eased = Mathf.SmoothStep(0f, 1f, t);
            transform.SetPositionAndRotation(
                Vector3.Lerp(from, to, eased),
                Quaternion.Slerp(fromRot, toRot, eased));
        }

        // A fitted orthographic size follows the window's shape. A set size, or a perspective FOV, is left alone.
        void Refit()
        {
            if (!Settings.Orthographic || Settings.OrthographicSize > 0f) return;
            if (cam == null) cam = GetComponent<Camera>();
            cam.orthographicSize = FitSize(cam.aspect);
        }

        (Vector3 pos, Quaternion rot) PoseFor(Vector3 focus, bool sideView)
        {
            if (RoomGrid.Current.Plane == RoomPlane.XY)
            {
                return (focus + new Vector3(0f, 0f, -Settings.Distance), Quaternion.identity);
            }

            Quaternion rot = Quaternion.Euler(sideView ? Settings.SideViewPitch : Settings.Pitch, 0f, 0f);
            return (focus + rot * new Vector3(0f, 0f, -Settings.Distance), rot);
        }
    }
}
