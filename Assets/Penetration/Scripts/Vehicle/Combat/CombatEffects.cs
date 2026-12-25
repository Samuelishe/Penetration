using UnityEngine;
using UnityEngine.Rendering;

namespace Penetration.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatEffects : MonoBehaviour
    {
        private Material material;
        private ParticleSystem cloud, sparks, flash;
        private readonly Color brass = new(1f, .72f, .29f, 1f);
        private readonly Color dust = new(.69f, .54f, .39f, .66f);

        private void Awake()
        {
            var shader = Resources.Load<Shader>("CombatFx");
            if (shader == null) return;
            material = new Material(shader);
            cloud = System("Combat smoke and dust", 180, -.11f);
            sparks = System("Combat fragments", 180, .61f);
            flash = System("Combat flash", 40, 0f);
        }

        public LineRenderer NewTrace(Vector3 position)
        {
            if (material == null) return null;
            var node = new GameObject("Projectile trace");
            node.transform.SetParent(transform, false);
            var line = node.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 2;
            line.SetPosition(0, position);
            line.SetPosition(1, position);
            line.startWidth = .034f;
            line.endWidth = .085f;
            line.startColor = new Color(1f, .59f, .19f, .48f);
            line.endColor = new Color(1f, .86f, .51f, 1f);
            return line;
        }

        public void Muzzle(Vector3 point, Vector3 direction)
        {
            Emit(flash, point, direction * 3f, brass, 5, .48f, .12f);
            Emit(flash, point, direction * 2f, new Color(1f, .97f, .73f), 2, .29f, .09f);
            Emit(cloud, point, direction * 1.6f + Vector3.up * .55f, new Color(.60f, .55f, .48f, .82f), 11, .47f, .7f);
        }

        public void Hit(HitOutcome hit, Vector3 point, Vector3 normal)
        {
            if (hit == HitOutcome.Terrain)
            {
                Emit(cloud, point, normal * 1.4f, dust, 10, .33f, .65f);
                return;
            }

            var color = hit switch
            {
                HitOutcome.Ricochet => new Color(.67f, .88f, 1f),
                HitOutcome.Blocked => new Color(.94f, .88f, .66f),
                HitOutcome.Destroyed => new Color(1f, .48f, .16f),
                _ => brass
            };
            Emit(sparks, point, normal * 3.2f, color, hit == HitOutcome.Destroyed ? 29 : 16, .093f, .32f);
            Emit(flash, point, normal, color, 4, hit == HitOutcome.Destroyed ? .85f : .32f, .18f);
            if (hit == HitOutcome.Penetration || hit == HitOutcome.Destroyed)
                Smoke(point, hit == HitOutcome.Destroyed);
        }

        public void Smoke(Vector3 point, bool wreck) => Emit(cloud, point, Vector3.up * .9f,
            wreck ? new Color(.13f, .12f, .11f, .86f) : new Color(.44f, .41f, .36f, .65f),
            7, wreck ? .80f : .36f, wreck ? 2.1f : .95f);

        internal void Fire(Vector3 point)
        {
            Emit(flash, point, Vector3.up * 1.45f, new Color(1f, .42f, .08f, .82f), 5, .42f, .46f);
            Emit(cloud, point + Vector3.up * .26f, Vector3.up * 1.25f,
                new Color(.24f, .19f, .15f, .76f), 5, .61f, 1.36f);
        }

        internal void Explosion(Vector3 point)
        {
            Emit(flash, point, Vector3.up * 4f, new Color(1f, .53f, .12f), 18, 1.28f, .54f);
            Emit(sparks, point, Vector3.up * 7f, brass, 68, .13f, .78f);
            Emit(cloud, point, Vector3.up * 3f, new Color(.20f, .15f, .12f, .9f), 35, 1.45f, 2.3f);
        }

        private static void Emit(ParticleSystem system, Vector3 point, Vector3 motion, Color color, int count,
            float size, float life)
        {
            if (system == null) return;
            for (var index = 0; index < count; index++)
            {
                var jitter = Random.insideUnitSphere;
                system.Emit(new ParticleSystem.EmitParams
                {
                    position = point + jitter * size * .28f,
                    velocity = motion * Random.Range(.48f, 1.18f) + jitter * motion.magnitude * .76f,
                    startSize = size * Random.Range(.65f, 1.3f),
                    startColor = color,
                    startLifetime = life * Random.Range(.64f, 1.2f)
                }, 1);
            }
        }

        private ParticleSystem System(string name, int limit, float gravity)
        {
            var node = new GameObject(name);
            node.transform.SetParent(transform, false);
            var system = node.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = limit;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var emission = system.emission;
            emission.enabled = false;
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.54f, .54f), new GradientAlphaKey(0, 1) });
            color.color = gradient;
            var renderer = node.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            system.Play();
            return system;
        }

        public void Clear()
        {
            cloud?.Clear();
            sparks?.Clear();
            flash?.Clear();
        }

        private void OnDestroy()
        {
            if (material != null) Destroy(material);
        }
    }
}
