using UnityEngine;

/// <summary>
/// Api di tanah yang ditinggalkan Fire Apple. Selama menyala, musuh yang berada di dalam radiusnya
/// ikut terbakar (Burn_Status). Memudar di akhir lalu hilang sendiri.
/// Dibuat lewat Fire_Patch.Spawn(...), tidak perlu dipasang manual.
///
/// Visual: kalau FireSettings.patchPrefab diisi, prefab itu yang dipakai (sprite / animasi / particle).
/// Kalau kosong, dipakai visual generate lama (glow + core + bara).
/// </summary>
public class Fire_Patch : MonoBehaviour
{
    const float FadeTime = 0.6f;

    Power_Fruit_Controller.FireSettings cfg;
    LayerMask mask;
    int layerId, order;
    float born, nextTick, nextEmber;

    // mode generate (fallback)
    SpriteRenderer glowSr, coreSr;

    // mode prefab
    bool usePrefab;
    bool particlesStopped;
    SpriteRenderer[] prefabSprites;
    float[] prefabBaseAlpha;
    ParticleSystem[] prefabParticles;

    public static void Spawn(Vector2 pos, Power_Fruit_Controller.FireSettings settings, LayerMask enemyMask, int sortingLayerId)
    {
        var go = new GameObject("Fire_Patch");
        go.transform.position = new Vector3(pos.x, pos.y, 0f);
        var p = go.AddComponent<Fire_Patch>();
        p.cfg = settings;
        p.mask = enemyMask;
        p.layerId = sortingLayerId;
        p.order = -Mathf.RoundToInt(pos.y * 100f) - 30;   // tepat di belakang unit yang berdiri di titik ini
        p.Build();
    }

    void Build()
    {
        born = Time.time;
        nextTick = Time.time;

        usePrefab = cfg.patchPrefab != null;
        if (usePrefab) BuildFromPrefab();
        else BuildGenerated();
    }

    // ---------- visual dari prefab ----------
    void BuildFromPrefab()
    {
        var inst = Instantiate(cfg.patchPrefab, transform.position, Quaternion.identity, transform);

        // Skala prefab supaya sesuai patchRadius. patchPrefabRadius = radius visual prefab pada skala 1.
        float s = cfg.patchRadius / Mathf.Max(0.01f, cfg.patchPrefabRadius);
        inst.transform.localScale = cfg.patchPrefab.transform.localScale * s;

        // SpriteRenderer: pindahkan ke sorting layer unit, Order = order dasar + Order asli di prefab
        // (Order di prefab dipakai sebagai offset antar-bagian, mis. glow 0, core 1, api 2).
        prefabSprites = inst.GetComponentsInChildren<SpriteRenderer>(true);
        prefabBaseAlpha = new float[prefabSprites.Length];
        for (int i = 0; i < prefabSprites.Length; i++)
        {
            var sr = prefabSprites[i];
            prefabBaseAlpha[i] = sr.color.a;
            sr.sortingLayerID = layerId;
            sr.sortingOrder = order + sr.sortingOrder;
        }

        // ParticleSystem: sorting yang sama
        prefabParticles = inst.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < prefabParticles.Length; i++)
        {
            var pr = prefabParticles[i].GetComponent<ParticleSystemRenderer>();
            if (pr == null) continue;
            pr.sortingLayerID = layerId;
            pr.sortingOrder = order + pr.sortingOrder;
        }
    }

    // ---------- visual generate (fallback lama) ----------
    void BuildGenerated()
    {
        Vector2 pos = transform.position;
        Color glow = cfg.fireColor; glow.a = 0.30f;
        Color core = Color.Lerp(cfg.fireColor, Color.yellow, 0.6f); core.a = 0.55f;

        glowSr = Power_Fruit_Fx.Make(transform, "Glow", Power_Fruit_Fx.Disc(), glow, pos,
                                     Vector2.one * cfg.patchRadius * 2f, 0f, layerId, order);
        coreSr = Power_Fruit_Fx.Make(transform, "Core", Power_Fruit_Fx.Disc(), core, pos,
                                     Vector2.one * cfg.patchRadius * 1.0f, 0f, layerId, order + 1);
    }

    void Update()
    {
        float age = Time.time - born;
        if (age >= cfg.patchDuration) { Destroy(gameObject); return; }

        float fade = Mathf.Clamp01((cfg.patchDuration - age) / FadeTime);   // memudar 0,6 detik terakhir

        if (usePrefab) UpdatePrefabVisual(fade);
        else UpdateGeneratedVisual(fade);

        if (Time.time >= nextTick)
        {
            nextTick = Time.time + Mathf.Max(0.05f, cfg.patchTick);
            Ignite();
        }
    }

    void UpdatePrefabVisual(float fade)
    {
        // Fade semua sprite di prefab
        for (int i = 0; i < prefabSprites.Length; i++)
        {
            var sr = prefabSprites[i];
            if (sr == null) continue;
            Color c = sr.color;
            c.a = prefabBaseAlpha[i] * fade;
            sr.color = c;
        }

        // Di fase fade, hentikan pemancaran particle (partikel yang ada habis sendiri)
        if (!particlesStopped && fade < 1f)
        {
            particlesStopped = true;
            for (int i = 0; i < prefabParticles.Length; i++)
                if (prefabParticles[i] != null)
                    prefabParticles[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    void UpdateGeneratedVisual(float fade)
    {
        float flick = 0.85f + Mathf.PerlinNoise(Time.time * 9f, transform.position.x) * 0.3f;

        if (glowSr != null)
        {
            glowSr.transform.localScale = Vector3.one * (cfg.patchRadius * 2f * flick);
            Color c = glowSr.color; c.a = 0.30f * fade; glowSr.color = c;
        }
        if (coreSr != null)
        {
            coreSr.transform.localScale = Vector3.one * (cfg.patchRadius * 1.0f * (2f - flick));
            Color c = coreSr.color; c.a = 0.55f * fade; coreSr.color = c;
        }

        if (Time.time >= nextEmber)
        {
            nextEmber = Time.time + 0.09f;
            Vector2 off = Random.insideUnitCircle * cfg.patchRadius * 0.8f;
            Power_Fruit_Fx.Ember((Vector2)transform.position + off, cfg.fireColor, layerId, order + 2, 0.12f, 0.5f, 0.9f);
        }
    }

    void Ignite()
    {
        var cols = Physics2D.OverlapCircleAll(transform.position, cfg.patchRadius, mask);
        for (int i = 0; i < cols.Length; i++)
        {
            Zombie_Health z = cols[i].GetComponentInParent<Zombie_Health>();
            if (z == null || z.IsDead) continue;
            Burn_Status.Apply(z, cfg.burnDamage, cfg.burnTick, cfg.burnDuration, cfg.fireColor);
        }
    }
}