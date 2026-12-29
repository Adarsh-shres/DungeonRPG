using UnityEngine;
using UnityEngine.Rendering;

// A detached burst can finish even when the enemy is disabled by the hit.
internal sealed class EnemyHitCue : MonoBehaviour
{
    private Material material;

    public static void Play(Vector3 point, Vector3 normal, bool parry = false, bool scrape = false)
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) return;

        var effect = new GameObject("Enemy hit sparks");
        effect.transform.SetPositionAndRotation(point + normal * 0.04f, Quaternion.LookRotation(normal));
        var cue = effect.AddComponent<EnemyHitCue>();
        var particles = effect.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = particles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.25f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.13f, 0.23f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 2.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.019f, 0.035f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            parry ? new Color(1f, 0.76f, 0.33f) : new Color(1f, 0.56f, 0.23f),
            new Color(1f, 0.94f, 0.75f));
        if (parry)
        {
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.23f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.007f, 0.013f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.3f, 2.8f);
        }
        if (scrape)
        {
            main.startLifetime = new ParticleSystem.MinMaxCurve(.07f, .14f);
            main.startSize = new ParticleSystem.MinMaxCurve(.003f, .007f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.7f, 1.55f);
        }
        main.gravityModifier = 0.3f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(scrape ? 9 : parry ? 22 : 12)) });

        var shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 62f;
        shape.radius = 0.03f;

        var color = particles.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;

        cue.material = new Material(shader);
        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = cue.material;
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 2f;
        renderer.velocityScale = parry ? 0.012f : 0.04f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        particles.Play();
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
