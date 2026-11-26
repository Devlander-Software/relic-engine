using System;
using UnityEngine;

namespace Devlander.RelicEngine
{
    // How the room camera is posed. The defaults give a tilted, narrow-FOV "diorama" view; a flat top-down or
    // side-on game sets pitch and distance to suit.
    [Serializable]
    public class CameraRigSettings
    {
        public float Pitch = 52f;
        public float SideViewPitch = 90f;
        public float Fov = 24f;
        public float Distance = 30f;
        public float SlideTime = 0.35f;
        public float NearClip = 1f;
        public float FarClip = 80f;
        public Color Background = new Color(0.16f, 0.18f, 0.24f);

        // An orthographic camera, usually for 2D games. OrthographicSize is half the view's height in world units; 0 fits
        // a whole room of RoomGrid.Current in view, refitted on every room entered so a new window shape is picked up.
        public bool Orthographic;
        public float OrthographicSize;
    }

    // Camera that frames one room and slides to the next, like a screen scroll. Rendering extras (post-processing,
    // depth of field) are the game's job: configure them on the camera after Create. On the XZ plane it looks down at
    // Pitch (SideViewPitch in side-view rooms); on the XY plane it faces the room head-on along +Z with north up.
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        public CameraRigSettings Settings { get; private set; } = new CameraRigSettings();

        public float SlideTime => Settings.SlideTime;
        public float Pitch => Settings.Pitch;
        public float Distance => Settings.Distance;
        public bool SideView { get; private set; }
        // The point the camera frames: the room it is looking at, or sliding to.
        public Vector3 Focus { get; private set; }
        // True while a slide is under way.
        public bool Sliding => t < 1f;

        Vector3 from, to;
        Quaternion fromRot = Quaternion.identity, toRot = Quaternion.identity;
        float t = 1f;
        Camera cam;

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

        // The orthographic size that fits a whole room of RoomGrid.Current in a view of this aspect (width / height).
        public static float FitSize(float aspect)
        {
            var grid = RoomGrid.Current;
            return Mathf.Max(grid.RoomDepth / 2f, grid.RoomWidth / 2f / Mathf.Max(aspect, 0.01f));
        }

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

        // With a SlideTime of zero or less, this snaps.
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

        // Moves a slide on by dt seconds. LateUpdate does this every frame; disable the component to drive it yourself.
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
