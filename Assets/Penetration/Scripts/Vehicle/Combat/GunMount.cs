using UnityEngine;

namespace Penetration.Combat
{
    [DefaultExecutionOrder(-60), DisallowMultipleComponent]
    public sealed class GunMount : MonoBehaviour
    {
        [SerializeField] private Transform turret, pitch, muzzle;
        private Quaternion turretRest, pitchRest;
        private Vector3 yawAxis, pitchAxis, forwardAxis;
        private MeshRenderer recoilMesh;
        private Vector3 recoilAxis;
        private float recoil;

        public Transform Muzzle => muzzle;
        public Transform Turret => turret;
        public Transform ElevatingPart => pitch;
        internal MeshFilter RecoilSurface { get; private set; }
        public Vector3 Direction => muzzle.TransformDirection(forwardAxis).normalized;
        public float Yaw { get; private set; }
        public float Elevation { get; private set; }
        public float YawRate { get; private set; }
        public float PitchRate { get; private set; }
        public bool AtLimit { get; private set; }

        public void Configure(Transform yawPivot, Transform pitchPivot, Transform muzzleSocket)
        {
            turret = yawPivot;
            pitch = pitchPivot;
            muzzle = muzzleSocket;
        }

        private void Awake()
        {
            turretRest = turret.localRotation;
            pitchRest = pitch.localRotation;
            yawAxis = turret.parent.InverseTransformDirection(transform.up);
            pitchAxis = pitch.parent.InverseTransformDirection(transform.right);
            forwardAxis = muzzle.InverseTransformDirection(transform.forward);
            if (pitch.TryGetComponent<MeshFilter>(out var source) &&
                pitch.TryGetComponent<MeshRenderer>(out var materialSource))
            {
                var mesh = new GameObject("Visual gun recoil");
                mesh.transform.SetParent(pitch, false);
                RecoilSurface = mesh.AddComponent<MeshFilter>();
                RecoilSurface.sharedMesh = source.sharedMesh;
                recoilMesh = mesh.AddComponent<MeshRenderer>();
                recoilMesh.sharedMaterials = materialSource.sharedMaterials;
                recoilMesh.shadowCastingMode = materialSource.shadowCastingMode;
                materialSource.enabled = false;
                recoilAxis = pitch.InverseTransformDirection(-Direction);
            }
        }

        public void Aim(WeaponDefinition definition, Vector3 point, float turnFactor, float seconds,
            float elevationFactor = 1f)
        {
            var desired = transform.InverseTransformDirection(point - muzzle.position);
            if (desired.sqrMagnitude < .0001f || seconds <= 0f) return;
            var horizontal = new Vector2(desired.x, desired.z).magnitude;
            var wantedYaw = horizontal > .001f ? Mathf.Atan2(desired.x, desired.z) * Mathf.Rad2Deg : Yaw;
            var wantedPitch = Mathf.Atan2(desired.y, horizontal) * Mathf.Rad2Deg;
            var limitedYaw = Mathf.Clamp(wantedYaw, definition.MinimumYaw, definition.MaximumYaw);
            var limitedPitch = Mathf.Clamp(wantedPitch, -definition.Depression, definition.Elevation);
            var oldYaw = Yaw;
            var oldPitch = Elevation;
            var freeRotation = definition.MaximumYaw - definition.MinimumYaw >= 359.99f;
            var yawStep = definition.YawSpeed * turnFactor * seconds;
            Yaw = freeRotation ? Mathf.DeltaAngle(0, Mathf.MoveTowardsAngle(Yaw, limitedYaw, yawStep))
                : Mathf.MoveTowards(Yaw, limitedYaw, yawStep);
            Elevation = Mathf.MoveTowards(Elevation, limitedPitch, definition.PitchSpeed * elevationFactor * seconds);
            YawRate = Mathf.Abs(Mathf.DeltaAngle(oldYaw, Yaw)) / seconds;
            PitchRate = Mathf.Abs(Elevation - oldPitch) / seconds;
            AtLimit = Mathf.Abs(wantedYaw - limitedYaw) > .1f || Mathf.Abs(wantedPitch - limitedPitch) > .1f;
            ApplyRotations();
        }

        public void Kick()
        {
            recoil = .095f;
            if (recoilMesh != null) recoilMesh.transform.localPosition = recoilAxis * recoil;
        }

        private void LateUpdate()
        {
            if (recoil <= 0f) return;
            recoil = Mathf.MoveTowards(recoil, 0f, .39f * Time.deltaTime);
            if (recoilMesh != null) recoilMesh.transform.localPosition = recoilAxis * recoil;
        }

        internal void SetRecoilAppearance(MaterialPropertyBlock properties) => recoilMesh?.SetPropertyBlock(properties);

        public void ResetPose()
        {
            Yaw = Elevation = YawRate = PitchRate = recoil = 0f;
            AtLimit = false;
            ApplyRotations();
            if (recoilMesh != null) recoilMesh.transform.localPosition = Vector3.zero;
        }

        private void ApplyRotations()
        {
            turret.localRotation = Quaternion.AngleAxis(Yaw, yawAxis) * turretRest;
            pitch.localRotation = Quaternion.AngleAxis(-Elevation, pitchAxis) * pitchRest;
        }
    }
}
