using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

public partial class MeasureApp
{
    void EnsureHierarchy()
    {
        markerRoot = EnsureRoot("MeasureMarkers");
        lineRoot = EnsureRoot("MeasureLines");
        badgeRoot = EnsureRoot("MeasureBadges");
        fillRoot = EnsureRoot("MeasureFills");
    }

    static Transform EnsureRoot(string name)
    {
        var found = GameObject.Find(name);
        if (found != null)
            return found.transform;
        return new GameObject(name).transform;
    }

    void EnsureReticleVisual()
    {
        if (reticle == null)
            return;

        var filter = reticle.GetComponent<MeshFilter>();
        reticleRenderer = reticle.GetComponent<MeshRenderer>();
        if (filter == null)
            filter = reticle.gameObject.AddComponent<MeshFilter>();
        if (reticleRenderer == null)
            reticleRenderer = reticle.gameObject.AddComponent<MeshRenderer>();

        var collider = reticle.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        filter.sharedMesh = CreateXzQuadMesh("ReticleQuad");
        reticle.localRotation = Quaternion.identity;

        var mat = reticleMaterial != null ? reticleMaterial : (Resources.Load<Material>("ReticleRing") ?? FindMaterial("ReticleRing"));
        if (mat != null)
            reticleRenderer.sharedMaterial = mat;

        reticleRenderer.shadowCastingMode = ShadowCastingMode.Off;
        reticleRenderer.receiveShadows = false;
        reticle.gameObject.SetActive(true);
    }

    void EnsureSnapHalo()
    {
        if (snapHalo != null)
            return;

        var go = new GameObject("SnapHalo");
        snapHalo = go.transform;
        var filter = go.AddComponent<MeshFilter>();
        snapHaloRenderer = go.AddComponent<MeshRenderer>();
        filter.sharedMesh = CreateXzQuadMesh("SnapHaloQuad");
        // SnapHalo.mat is not referenced by the scene, so a name lookup can miss it in a player
        // build and leave the default Standard material, which renders magenta under URP.
        var mat = snapHaloMaterial != null ? snapHaloMaterial : (Resources.Load<Material>("SnapHalo") ?? FindMaterial("SnapHalo"));
        if (mat == null)
            mat = pointDotMaterial != null ? pointDotMaterial : FindMaterial("PointDot");
        if (mat != null)
            snapHaloRenderer.sharedMaterial = mat;
        else
            snapHaloRenderer.enabled = false;
        snapHaloRenderer.shadowCastingMode = ShadowCastingMode.Off;
        snapHaloRenderer.receiveShadows = false;
        go.SetActive(false);
    }

    void EnsureMarkerTemplate()
    {
        if (markerTemplate != null)
        {
            markerTemplate.gameObject.SetActive(false);
            return;
        }

        var go = new GameObject("PointMarkerTemplate");
        markerTemplate = go.transform;
        var filter = go.AddComponent<MeshFilter>();
        var renderer = go.AddComponent<MeshRenderer>();
        filter.sharedMesh = CreateXyQuadMesh("PointDotQuad");
        var mat = pointDotMaterial != null ? pointDotMaterial : (Resources.Load<Material>("PointDot") ?? FindMaterial("PointDot"));
        if (mat != null)
            renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        go.SetActive(false);
    }

    void EnsureLineTemplates()
    {
        if (committedLineTemplate == null)
        {
            var existing = GameObject.Find("MeasureLine");
            if (existing != null)
                committedLineTemplate = existing.GetComponent<LineRenderer>();
        }

        if (committedLineTemplate == null)
        {
            var go = new GameObject("MeasureLine");
            committedLineTemplate = go.AddComponent<LineRenderer>();
        }

        ConfigureLine(committedLineTemplate, FindMaterial("CommittedLine") ?? FindMaterial("MeasureLine"), 0f);
        committedLineTemplate.gameObject.SetActive(false);

        if (previewLine == null)
        {
            var existing = GameObject.Find("PreviewLine");
            if (existing != null)
                previewLine = existing.GetComponent<LineRenderer>();
        }

        if (previewLine == null)
        {
            var go = new GameObject("PreviewLine");
            previewLine = go.AddComponent<LineRenderer>();
        }

        ConfigureLine(previewLine, FindMaterial("PreviewLine"), 0.04f);
        previewLine.gameObject.SetActive(true);
        previewLine.positionCount = 0;
    }

    void EnsureHeightGuide()
    {
        if (heightGuide != null)
            return;

        var existing = GameObject.Find("HeightGuide");
        if (existing != null)
            heightGuide = existing.GetComponent<LineRenderer>();

        if (heightGuide == null)
        {
            var go = new GameObject("HeightGuide");
            heightGuide = go.AddComponent<LineRenderer>();
        }

        ConfigureLine(heightGuide, FindMaterial("HeightGuide") ?? FindMaterial("PreviewLine"), 0.05f);
        heightGuide.positionCount = 0;
    }

    static void ConfigureLine(LineRenderer line, Material material, float dashPeriod)
    {
        line.useWorldSpace = true;
        line.positionCount = 0;
        line.numCapVertices = 4;
        line.numCornerVertices = 4;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Tile;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (material != null)
        {
            line.sharedMaterial = material;
            if (material.HasProperty("_Dash") && dashPeriod > 0f)
            {
                line.material = material;
                line.material.SetFloat("_Dash", dashPeriod);
            }
        }

        line.startWidth = 0.006f;
        line.endWidth = 0.006f;
        line.widthMultiplier = 1f;
    }

    void EnsureLabelTemplate()
    {
        if (labelTemplate != null)
        {
            labelTemplate.gameObject.SetActive(false);
            return;
        }

        var world = new GameObject("DistanceLabelTemplate", typeof(Canvas), typeof(CanvasScaler));
        var canvas = world.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 50;
        var rt = world.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(420f, 140f);
        world.transform.localScale = Vector3.one * 0.001f;

        var bgGo = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(world.transform, false);
        var bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = Vector2.zero;
        bgRt.anchorMax = Vector2.one;
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        var bg = bgGo.GetComponent<Image>();
        bg.color = new Color(0.05f, 0.07f, 0.1f, 0.82f);
        var pill = FindSprite("Pill") ?? FindSprite("RoundedRect");
        if (pill != null)
        {
            bg.sprite = pill;
            bg.type = Image.Type.Sliced;
        }

        var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textGo.transform.SetParent(world.transform, false);
        var textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(16f, 8f);
        textRt.offsetMax = new Vector2(-16f, -8f);
        var text = textGo.GetComponent<Text>();
        text.font = UiFont();
        text.fontSize = 64;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 28;
        text.resizeTextMaxSize = 68;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.text = "";
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;

        labelTemplate = world.transform;
        labelTemplate.gameObject.SetActive(false);
    }

    void EnsureScanHint()
    {
        if (scanHint != null)
            return;

        var canvas = chromeCanvas != null ? chromeCanvas : FindFirstObjectByType<Canvas>();
        if (canvas == null)
            return;

        var parent = canvas.transform.Find("SafeArea") ?? canvas.transform;
        var go = new GameObject("ScanHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(Outline));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.08f, 0.76f);
        rt.anchorMax = new Vector2(0.92f, 0.90f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        scanHint = go.GetComponent<Text>();
        scanHint.font = UiFont();
        scanHint.fontSize = 42;
        scanHint.alignment = TextAnchor.MiddleCenter;
        scanHint.color = Color.white;
        scanHint.text = "Move your phone slowly to find a surface";
        var outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);
    }

    void UpdateScanHint()
    {
        if (scanHint == null || scanHintHidden)
            return;

        if (planeManager != null && planeManager.trackables.count > 0)
        {
            TryHideScanHint();
            return;
        }

        float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 2.2f);
        var c = scanHint.color;
        c.a = pulse;
        scanHint.color = c;
    }

    void TryHideScanHint(bool hasSurfaceHit = false)
    {
        if (scanHintHidden || scanHint == null)
            return;
        bool hasPlane = planeManager != null && planeManager.trackables.count > 0;
        if (!hasPlane && !hasSurfaceHit && currentHit == null)
            return;

        scanHintHidden = true;
        scanHint.gameObject.SetActive(false);
    }

    static Mesh CreateXzQuadMesh(string name)
    {
        var mesh = new Mesh { name = name };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, 0f, -0.5f),
            new Vector3(0.5f, 0f, -0.5f),
            new Vector3(-0.5f, 0f, 0.5f),
            new Vector3(0.5f, 0f, 0.5f)
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Mesh CreateXyQuadMesh(string name)
    {
        var mesh = new Mesh { name = name };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f),
            new Vector3(0.5f, 0.5f, 0f)
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f)
        };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Material FindMaterial(string assetName)
    {
        var mats = Resources.FindObjectsOfTypeAll<Material>();
        foreach (var mat in mats)
        {
            if (mat != null && mat.name == assetName)
                return mat;
        }

        return null;
    }

    static Sprite FindSprite(string assetName)
    {
        var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
        foreach (var sprite in sprites)
        {
            if (sprite != null && sprite.name == assetName)
                return sprite;
        }

        return null;
    }
}
