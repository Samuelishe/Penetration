using UnityEngine;

namespace Penetration.Combat
{
    public enum ArmamentGroup { Main, Secondary }
    public enum GunReadiness { Ready, Aiming, OutsideSector, Reloading, Empty, Disabled, Obstructed }

    [DefaultExecutionOrder(-60), DisallowMultipleComponent]
    public sealed class GunMount : MonoBehaviour
    {
        [SerializeField] private Transform turret, pitch, muzzle;
        [SerializeField] private string id, label;
        [SerializeField] private ArmamentGroup group;
        [SerializeField] private WeaponDefinition definition;
        [SerializeField] private ModuleId gunModule = ModuleId.Gun, traverseModule = ModuleId.Traverse,
            rackModule = ModuleId.AmmoRack;
        [SerializeField] private Transform optics;
        [SerializeField, Min(0f)] private float fireTolerance;
        private Quaternion turretRest, pitchRest;
        private Vector3 yawAxis, pitchAxis, forwardAxis;
        private Quaternion referenceRotation;
        private MeshRenderer recoilMesh;
        private Vector3 recoilAxis;
        private float recoil;

        public Transform Muzzle => muzzle;
        public Transform Turret => turret;
        public Transform ElevatingPart => pitch;
        public Transform Optics => optics;
        public string Id => id;
        public string Label => label;
        public ArmamentGroup Group => group;
        public WeaponDefinition Definition { get; internal set; }
        public WeaponState State { get; internal set; }
        public GunReadiness Readiness { get; internal set; }
        internal ShotSpread AimSpread { get; set; }
        public ModuleId GunModule => gunModule;
        public ModuleId TraverseModule => traverseModule;
        public ModuleId RackModule => rackModule;
        internal float FireTolerance => fireTolerance;
        public WeaponDefinition ConfiguredWeapon => definition;
        internal Vector3 NeutralDirection => transform.rotation * referenceRotation * Vector3.forward;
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

        public void ConfigureInstallation(string installationId, string displayName, WeaponDefinition weapon,
            ModuleId gun, ModuleId traverse, ModuleId rack, Transform sight, ArmamentGroup armament,
            float tolerance)
        {
            id = installationId;
            label = displayName;
            definition = weapon;
            gunModule = gun;
            traverseModule = traverse;
            rackModule = rack;
            optics = sight;
            group = armament;
            fireTolerance = tolerance;
        }

        private void Awake()
        {
            turretRest = turret.localRotation;
            pitchRest = pitch.localRotation;
            yawAxis = turret.parent.InverseTransformDirection(transform.up);
            var forward = definition == null ? transform.forward : (muzzle.position - pitch.position).normalized;
            referenceRotation = Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(forward, transform.up);
            var lateral = definition == null ? transform.right : Vector3.Cross(transform.up, forward).normalized;
            pitchAxis = pitch.parent.InverseTransformDirection(lateral);
            forwardAxis = muzzle.InverseTransformDirection(forward);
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
            if ((point - muzzle.position).sqrMagnitude < .0001f || seconds <= 0f) return;
            DesiredAngles(point, out var wantedYaw, out var wantedPitch);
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

        internal bool Fits(Vector3 point)
        {
            DesiredAngles(point, out var yaw, out var elevation);
            return yaw >= Definition.MinimumYaw - .01f && yaw <= Definition.MaximumYaw + .01f &&
                   elevation >= -Definition.Depression - .01f && elevation <= Definition.Elevation + .01f;
        }

        private void DesiredAngles(Vector3 point, out float yaw, out float elevation)
        {
            var span = point - muzzle.position;
            var local = definition == null ? transform.InverseTransformDirection(span) :
                Quaternion.Inverse(transform.rotation * referenceRotation) * span;
            var horizontal = new Vector2(local.x, local.z).magnitude;
            yaw = horizontal > .001f ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : Yaw;
            elevation = Mathf.Atan2(local.y, horizontal) * Mathf.Rad2Deg;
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
