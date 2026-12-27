using UnityEngine;

namespace IntoTheAbyss.Submarine
{
    /// <summary>Builds the particle systems used by damage points, tools and the underwater camera.</summary>
    public static class SubFX
    {
        public enum Kind { WaterSpray, Steam, Sparks, Smoke, Bubbles, WeldSparks, Snow, HammerSparks }

        public static ParticleSystem Make(Transform parent, Kind kind, SubFXLibrary lib, Vector3 localPos, Quaternion localRot)
        {
            var go = new GameObject("FX_" + kind);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.layer = parent.gameObject.layer;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            var em = ps.emission;
            var sh = ps.shape;
            var col = ps.colorOverLifetime;
            var size = ps.sizeOverLifetime;
            var r = go.GetComponent<ParticleSystemRenderer>();
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            sh.shapeType = ParticleSystemShapeType.Cone;
            Gradient g = new Gradient();
            switch (kind)
            {
                case Kind.WaterSpray:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
                    main.startColor = new Color(0.7f, 0.85f, 0.9f, 0.55f);
                    main.gravityModifier = 1.0f;
                    main.maxParticles = 400;
                    em.rateOverTime = 140;
                    sh.angle = 9; sh.radius = 0.02f;
                    r.sharedMaterial = lib.soft;
                    r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1.5f;
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                              new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
                    break;
                case Kind.Steam:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 3.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
                    main.startColor = new Color(0.9f, 0.9f, 0.88f, 0.35f);
                    main.gravityModifier = -0.05f;
                    main.maxParticles = 300;
                    em.rateOverTime = 60;
                    sh.angle = 14; sh.radius = 0.02f;
                    r.sharedMaterial = lib.smoke;
                    size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.4f, 1, 3.5f));
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                              new[] { new GradientAlphaKey(0.9f, 0), new GradientAlphaKey(0, 1) });
                    break;
                case Kind.Sparks:
                case Kind.WeldSparks:
                case Kind.HammerSparks:
                    bool weld = kind == Kind.WeldSparks;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, weld ? 0.45f : 0.6f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, weld ? 3.5f : 4.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.025f);
                    main.startColor = new Color(1f, 0.72f, 0.3f, 1f);
                    main.gravityModifier = 0.8f;
                    main.maxParticles = 300;
                    em.rateOverTime = weld ? 160 : 0;
                    if (!weld && kind == Kind.Sparks)
                        em.SetBursts(new[] { new ParticleSystem.Burst(0f, 8, 25, 50, 0.35f) { probability = 0.5f } });
                    sh.angle = weld ? 55 : 40; sh.radius = 0.01f;
                    r.sharedMaterial = lib.spark;
                    r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.04f; r.lengthScale = 1f;
                    g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0), new GradientColorKey(new Color(1f, 0.35f, 0.05f), 1) },
                              new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
                    var coll = ps.collision;
                    coll.enabled = true; coll.type = ParticleSystemCollisionType.World; coll.dampen = 0.5f; coll.bounce = 0.3f;
                    coll.collidesWith = ~(1 << 2); coll.quality = ParticleSystemCollisionQuality.Low;
                    break;
                case Kind.Smoke:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.5f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
                    main.startColor = new Color(0.12f, 0.12f, 0.12f, 0.5f);
                    main.gravityModifier = -0.04f;
                    main.maxParticles = 120;
                    em.rateOverTime = 14;
                    sh.angle = 30; sh.radius = 0.1f;
                    r.sharedMaterial = lib.smoke;
                    size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 2.5f));
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                              new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0, 1) });
                    break;
                case Kind.Bubbles:
                    main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.12f);
                    main.startColor = new Color(0.8f, 0.95f, 1f, 0.7f);
                    main.gravityModifier = -0.12f;
                    main.maxParticles = 300;
                    em.rateOverTime = 45;
                    sh.angle = 25; sh.radius = 0.08f;
                    r.sharedMaterial = lib.bubble;
                    var noise = ps.noise; noise.enabled = true; noise.strength = 0.4f; noise.frequency = 0.8f;
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                              new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.1f), new GradientAlphaKey(0, 1) });
                    break;
                case Kind.Snow:
                    main.startLifetime = 9f;
                    main.startSpeed = 0f;
                    main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.035f);
                    main.startColor = new Color(0.75f, 0.85f, 0.8f, 0.6f);
                    main.gravityModifier = 0.002f;
                    main.maxParticles = 1500;
                    em.rateOverTime = 160;
                    sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(18, 12, 18);
                    r.sharedMaterial = lib.snow ? lib.snow : lib.soft;
                    var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                    vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f); vel.y = new ParticleSystem.MinMaxCurve(-0.08f, -0.02f); vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                    g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                              new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(1, 0.8f), new GradientAlphaKey(0, 1) });
                    break;
            }
            col.enabled = true; col.color = g;
            return ps;
        }
    }
}
