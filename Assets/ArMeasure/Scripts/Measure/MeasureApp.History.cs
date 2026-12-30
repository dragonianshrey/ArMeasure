using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

public partial class MeasureApp
{
    [Serializable]
    class HistoryEntry
    {
        public string id;
        public string timestamp;
        public string mode;
        public string summaryMetric;
        public string summaryImperial;
        public string details;
        public string note;
        public string thumbFile;
    }

    [Serializable]
    class HistoryStore
    {
        public List<HistoryEntry> entries = new List<HistoryEntry>();
    }

    HistoryStore historyStore = new HistoryStore();
    bool isHistoryOpen;

    GameObject historyTopBarRoot;
    GameObject savePillRoot;
    GameObject historyPillRoot;
    GameObject historyDrawerRoot;
    RectTransform historyListContent;
    Text historyEmptyText;
    readonly List<Texture2D> loadedThumbTextures = new List<Texture2D>();

    string HistoryDir => Path.Combine(Application.persistentDataPath, "history");
    string HistoryJsonPath => Path.Combine(HistoryDir, "history.json");
    string HistoryThumbsDir => Path.Combine(HistoryDir, "thumbs");

    void LoadHistory()
    {
        try
        {
            if (!File.Exists(HistoryJsonPath))
            {
                historyStore = new HistoryStore();
                return;
            }

            string json = File.ReadAllText(HistoryJsonPath, Encoding.UTF8);
            var loaded = JsonUtility.FromJson<HistoryStore>(json);
            historyStore = loaded != null && loaded.entries != null ? loaded : new HistoryStore();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[ArMeasure] Failed to load history: " + ex.Message);
            historyStore = new HistoryStore();
        }
    }

    void SaveHistoryToDisk()
    {
        try
        {
            Directory.CreateDirectory(HistoryDir);
            string json = JsonUtility.ToJson(historyStore, true);
            File.WriteAllText(HistoryJsonPath, json, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[ArMeasure] Failed to save history: " + ex.Message);
        }
    }

    bool HasCompletedMeasurement()
    {
        return TryBuildCurrentMeasurementSummary(out _, out _, out _, out _);
    }

    bool TryBuildCurrentMeasurementSummary(out string modeName, out string metric, out string imperial, out string details)
    {
        modeName = null;
        metric = null;
        imperial = null;
        details = null;

        // Prefer active mode first, then fall back to any other completed measurement on screen.
        if (TrySummarizeMode(mode, out modeName, out metric, out imperial, out details))
            return true;

        MeasureMode[] order = { MeasureMode.Volume, MeasureMode.Area, MeasureMode.Height, MeasureMode.Distance };
        for (int i = 0; i < order.Length; i++)
        {
            if (order[i] == mode)
                continue;
            if (TrySummarizeMode(order[i], out modeName, out metric, out imperial, out details))
                return true;
        }

        return false;
    }

    bool TrySummarizeMode(MeasureMode m, out string modeName, out string metric, out string imperial, out string details)
    {
        modeName = null;
        metric = null;
        imperial = null;
        details = null;

        if (m == MeasureMode.Distance)
        {
            Chain target = current != null && current.points.Count >= 2 ? current : null;
            if (target == null)
            {
                for (int i = chains.Count - 1; i >= 0; i--)
                {
                    if (chains[i].points.Count >= 2)
                    {
                        target = chains[i];
                        break;
                    }
                }
            }
            if (target == null)
                return false;

            float total = 0f;
            var parts = new List<string>(target.points.Count - 1);
            for (int i = 1; i < target.points.Count; i++)
            {
                float d = Vector3.Distance(target.points[i - 1].position, target.points[i].position);
                total += d;
                parts.Add(FormatDistanceForSystem(d, UnitSystem.Metric));
            }

            modeName = "Distance";
            metric = FormatDistanceForSystem(total, UnitSystem.Metric);
            imperial = FormatDistanceForSystem(total, UnitSystem.Imperial);
            details = parts.Count > 1 ? string.Join(" + ", parts) : "1 segment";
            return true;
        }

        if (m == MeasureMode.Area)
        {
            AreaShape target = currentArea != null && currentArea.points.Count >= 3 ? currentArea : null;
            if (target == null)
            {
                for (int i = areas.Count - 1; i >= 0; i--)
                {
                    if (areas[i].points.Count >= 3)
                    {
                        target = areas[i];
                        break;
                    }
                }
            }
            if (target == null)
                return false;

            var pts = new List<Vector3>(target.points.Count);
            float perim = 0f;
            for (int i = 0; i < target.points.Count; i++)
            {
                pts.Add(target.points[i].position);
                perim += Vector3.Distance(target.points[i].position, target.points[(i + 1) % target.points.Count].position);
            }

            float areaSqM = PolygonArea(pts, target.planeNormal);
            modeName = "Area";
            metric = FormatAreaForSystem(areaSqM, UnitSystem.Metric);
            imperial = FormatAreaForSystem(areaSqM, UnitSystem.Imperial);
            details = $"{target.points.Count} corners, perim {FormatDistanceForSystem(perim, UnitSystem.Metric)}";
            return true;
        }

        if (m == MeasureMode.Height)
        {
            HeightMeasure target = currentHeight != null && currentHeight.hasBase && currentHeight.hasTop ? currentHeight : null;
            if (target == null)
            {
                for (int i = heights.Count - 1; i >= 0; i--)
                {
                    if (heights[i].hasBase && heights[i].hasTop)
                    {
                        target = heights[i];
                        break;
                    }
                }
            }
            if (target == null)
                return false;

            float h = Vector3.Distance(target.basePoint.position, target.topPoint.position);
            modeName = "Height";
            metric = FormatDistanceForSystem(h, UnitSystem.Metric);
            imperial = FormatDistanceForSystem(h, UnitSystem.Imperial);
            details = "Vertical height";
            return true;
        }

        if (m == MeasureMode.Volume)
        {
            VolumeBox target = currentVolume != null && currentVolume.step >= 4 ? currentVolume : null;
            if (target == null)
            {
                for (int i = volumes.Count - 1; i >= 0; i--)
                {
                    if (volumes[i].step >= 4)
                    {
                        target = volumes[i];
                        break;
                    }
                }
            }
            if (target == null)
                return false;

            float vol = target.length * target.width * target.height;
            modeName = "Volume";
            metric = FormatVolumeForSystem(vol, UnitSystem.Metric);
            imperial = FormatVolumeForSystem(vol, UnitSystem.Imperial);
            details = $"{FormatDistanceForSystem(target.length, UnitSystem.Metric)} × {FormatDistanceForSystem(target.width, UnitSystem.Metric)} × {FormatDistanceForSystem(target.height, UnitSystem.Metric)}";
            return true;
        }

        return false;
    }

    static string FormatDistanceForSystem(float meters, UnitSystem system)
    {
        if (system == UnitSystem.Metric)
            return meters < 1f ? $"{meters * 100f:0.#} cm" : $"{meters:0.00} m";

        const float metersToFeet = 3.280839895f;
        const float metersToInches = 39.37007874f;
        float feet = meters * metersToFeet;
        return feet < 1f ? $"{meters * metersToInches:0.#} in" : $"{feet:0.00} ft";
    }

    static string FormatAreaForSystem(float squareMeters, UnitSystem system)
    {
        if (system == UnitSystem.Metric)
            return squareMeters < 0.1f ? $"{squareMeters:0.000} m²" : $"{squareMeters:0.00} m²";

        const float sqMToSqFt = 10.76391041671f;
        float sqft = squareMeters * sqMToSqFt;
        return sqft < 0.1f ? $"{sqft:0.000} ft²" : $"{sqft:0.00} ft²";
    }

    void SaveCurrentMeasurementToHistory(Texture2D optionalSourceTexture)
    {
        if (!TryBuildCurrentMeasurementSummary(out string modeName, out string metric, out string imperial, out string details))
            return;

        string id = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        string thumbFile = "";

        if (optionalSourceTexture != null)
        {
            thumbFile = SaveThumbnailFromTexture(optionalSourceTexture, id);
        }

        var entry = new HistoryEntry
        {
            id = id,
            timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            mode = modeName,
            summaryMetric = metric,
            summaryImperial = imperial,
            details = details,
            note = "",
            thumbFile = thumbFile
        };

        historyStore.entries.Insert(0, entry);
        SaveHistoryToDisk();
    }

    string SaveThumbnailFromTexture(Texture2D source, string id)
    {
        try
        {
            Directory.CreateDirectory(HistoryThumbsDir);
            int targetW = 240;
            int targetH = Mathf.Max(120, Mathf.RoundToInt(source.height * (targetW / (float)Mathf.Max(source.width, 1))));

            var rt = RenderTexture.GetTemporary(targetW, targetH, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            Texture2D thumb = null;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                thumb = new Texture2D(targetW, targetH, TextureFormat.RGB24, false);
                thumb.ReadPixels(new Rect(0, 0, targetW, targetH), 0, 0, false);
                thumb.Apply(false, false);
                byte[] jpg = thumb.EncodeToJPG(78);
                if (jpg != null && jpg.Length > 0)
                {
                    string fileName = id + ".jpg";
                    File.WriteAllBytes(Path.Combine(HistoryThumbsDir, fileName), jpg);
                    return fileName;
                }
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                if (thumb != null)
                    Destroy(thumb);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[ArMeasure] Thumbnail save skipped: " + ex.Message);
        }

        return "";
    }

    public void OnSaveButtonClicked()
    {
        if (captureInProgress || !HasCompletedMeasurement())
            return;
        StartCoroutine(SaveWithThumbnailRoutine());
    }

    IEnumerator SaveWithThumbnailRoutine()
    {
        captureInProgress = true;
        SetChromeVisible(false);
        BeginCleanCapture();
        yield return null;
        ApplyCaptureHide();
        yield return new WaitForEndOfFrame();

        Texture2D tex = null;
        try
        {
            tex = ScreenCapture.CaptureScreenshotAsTexture();
            SaveCurrentMeasurementToHistory(tex);
        }
        finally
        {
            if (tex != null)
                Destroy(tex);
            EndCleanCapture();
            SetChromeVisible(true);
            captureInProgress = false;
        }

        AndroidHaptics.LightTap();
        ShowTemporaryHint("Saved to History");
        RefreshHistoryTopPills();
    }

    void EnsureHistoryUi()
    {
        if (historyTopBarRoot != null)
            return;

        var canvas = chromeCanvas != null ? chromeCanvas : FindFirstObjectByType<Canvas>();
        if (canvas == null)
            return;

        var parent = canvas.transform.Find("SafeArea") ?? canvas.transform;
        var pillSprite = FindSprite("Pill") ?? FindSprite("RoundedRect");

        // Top-right container for Save & History pills
        historyTopBarRoot = new GameObject("HistoryTopBar", typeof(RectTransform));
        historyTopBarRoot.transform.SetParent(parent, false);
        var barRt = historyTopBarRoot.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(1f, 1f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(1f, 1f);
        barRt.anchoredPosition = new Vector2(-18f, -18f);
        barRt.sizeDelta = new Vector2(360f, 68f);

        historyPillRoot = CreateTopPillButton(historyTopBarRoot.transform, "HistoryButton", "History",
            new Vector2(-0f, 0f), new Vector2(164f, 68f), pillSprite, OpenHistoryDrawer);

        savePillRoot = CreateTopPillButton(historyTopBarRoot.transform, "SaveButton", "Save",
            new Vector2(-178f, 0f), new Vector2(142f, 68f), pillSprite, OnSaveButtonClicked);
        savePillRoot.SetActive(false);

        BuildHistoryDrawer(parent, pillSprite);
    }

    static GameObject CreateTopPillButton(Transform parent, string name, string labelText, Vector2 anchoredPos, Vector2 size, Sprite sprite, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        var img = go.GetComponent<Image>();
        img.color = new Color(0.05f, 0.07f, 0.1f, 0.78f);
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
        }

        var btn = go.GetComponent<Button>();
        btn.onClick.AddListener(onClick);

        var txtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(go.transform, false);
        var txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(12f, 4f);
        txtRt.offsetMax = new Vector2(-12f, -4f);

        var txt = txtGo.GetComponent<Text>();
        txt.font = UiFont();
        txt.fontSize = 28;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = Color.white;
        txt.text = labelText;
        txt.raycastTarget = false;
        return go;
    }

    void BuildHistoryDrawer(Transform parent, Sprite pillSprite)
    {
        historyDrawerRoot = new GameObject("HistoryDrawer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        historyDrawerRoot.transform.SetParent(parent, false);
        var drawerRt = historyDrawerRoot.GetComponent<RectTransform>();
        drawerRt.anchorMin = Vector2.zero;
        drawerRt.anchorMax = Vector2.one;
        drawerRt.offsetMin = Vector2.zero;
        drawerRt.offsetMax = Vector2.zero;

        var bg = historyDrawerRoot.GetComponent<Image>();
        bg.color = new Color(0.04f, 0.06f, 0.09f, 0.95f);
        bg.raycastTarget = true; // Blocks touches from passing through to AR

        // Header
        var header = new GameObject("Header", typeof(RectTransform));
        header.transform.SetParent(historyDrawerRoot.transform, false);
        var hRt = header.GetComponent<RectTransform>();
        hRt.anchorMin = new Vector2(0f, 1f);
        hRt.anchorMax = new Vector2(1f, 1f);
        hRt.pivot = new Vector2(0.5f, 1f);
        hRt.anchoredPosition = new Vector2(0f, -16f);
        hRt.sizeDelta = new Vector2(-36f, 84f);

        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        titleGo.transform.SetParent(header.transform, false);
        var titleRt = titleGo.GetComponent<RectTransform>();
        titleRt.anchorMin = new Vector2(0f, 0f);
        titleRt.anchorMax = new Vector2(0.45f, 1f);
        titleRt.offsetMin = new Vector2(8f, 0f);
        titleRt.offsetMax = Vector2.zero;
        var title = titleGo.GetComponent<Text>();
        title.font = UiFont();
        title.fontSize = 42;
        title.fontStyle = FontStyle.Bold;
        title.alignment = TextAnchor.MiddleLeft;
        title.color = Color.white;
        title.text = "History";
        title.raycastTarget = false;

        CreateTopPillButton(header.transform, "CloseHistoryButton", "Close",
            new Vector2(0f, -8f), new Vector2(138f, 68f), pillSprite, CloseHistoryDrawer);

        CreateTopPillButton(header.transform, "ExportCsvButton", "Export CSV",
            new Vector2(-152f, -8f), new Vector2(210f, 68f), pillSprite, ExportHistoryCsv);

        // Scroll area
        var scrollGo = new GameObject("ScrollView", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        scrollGo.transform.SetParent(historyDrawerRoot.transform, false);
        var sRt = scrollGo.GetComponent<RectTransform>();
        sRt.anchorMin = Vector2.zero;
        sRt.anchorMax = Vector2.one;
        sRt.offsetMin = new Vector2(18f, 18f);
        sRt.offsetMax = new Vector2(-18f, -112f);

        var scrollBg = scrollGo.GetComponent<Image>();
        scrollBg.color = new Color(0f, 0f, 0f, 0.01f);

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollGo.transform, false);
        historyListContent = contentGo.GetComponent<RectTransform>();
        historyListContent.anchorMin = new Vector2(0f, 1f);
        historyListContent.anchorMax = new Vector2(1f, 1f);
        historyListContent.pivot = new Vector2(0.5f, 1f);
        historyListContent.anchoredPosition = Vector2.zero;
        historyListContent.sizeDelta = new Vector2(0f, 0f);

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 16f;
        vlg.padding = new RectOffset(4, 4, 8, 24);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = contentGo.GetComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.viewport = sRt;
        scroll.content = historyListContent;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.scrollSensitivity = 25f;

        // Empty state label
        var emptyGo = new GameObject("EmptyLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        emptyGo.transform.SetParent(scrollGo.transform, false);
        var eRt = emptyGo.GetComponent<RectTransform>();
        eRt.anchorMin = Vector2.zero;
        eRt.anchorMax = Vector2.one;
        eRt.offsetMin = Vector2.zero;
        eRt.offsetMax = Vector2.zero;
        historyEmptyText = emptyGo.GetComponent<Text>();
        historyEmptyText.font = UiFont();
        historyEmptyText.fontSize = 32;
        historyEmptyText.alignment = TextAnchor.MiddleCenter;
        historyEmptyText.color = new Color(1f, 1f, 1f, 0.55f);
        historyEmptyText.text = "No saved measurements yet";
        historyEmptyText.raycastTarget = false;

        historyDrawerRoot.SetActive(false);
    }

    void RefreshHistoryTopPills()
    {
        if (historyTopBarRoot == null)
            return;

        bool showTop = !captureClean && !isHistoryOpen;
        historyTopBarRoot.SetActive(showTop);
        if (showTop && savePillRoot != null)
            savePillRoot.SetActive(HasCompletedMeasurement());
    }

    public void OpenHistoryDrawer()
    {
        EnsureHistoryUi();
        if (historyDrawerRoot == null)
            return;

        CancelActiveTouch();
        HideLoupe();
        isHistoryOpen = true;
        historyDrawerRoot.transform.SetAsLastSibling();
        historyDrawerRoot.SetActive(true);
        RefreshHistoryTopPills();
        RebuildHistoryList();
    }

    public void CloseHistoryDrawer()
    {
        isHistoryOpen = false;
        if (historyDrawerRoot != null)
            historyDrawerRoot.SetActive(false);
        ClearLoadedThumbTextures();
        RefreshHistoryTopPills();
    }

    void ClearLoadedThumbTextures()
    {
        for (int i = 0; i < loadedThumbTextures.Count; i++)
        {
            if (loadedThumbTextures[i] != null)
                Destroy(loadedThumbTextures[i]);
        }
        loadedThumbTextures.Clear();
    }

    void RebuildHistoryList()
    {
        if (historyListContent == null)
            return;

        ClearLoadedThumbTextures();
        for (int i = historyListContent.childCount - 1; i >= 0; i--)
            Destroy(historyListContent.GetChild(i).gameObject);

        bool hasItems = historyStore != null && historyStore.entries != null && historyStore.entries.Count > 0;
        if (historyEmptyText != null)
            historyEmptyText.gameObject.SetActive(!hasItems);

        if (!hasItems)
            return;

        var cardSprite = FindSprite("RoundedRect") ?? FindSprite("Pill");
        for (int i = 0; i < historyStore.entries.Count; i++)
            CreateHistoryRowCard(historyStore.entries[i], cardSprite);
    }

    void CreateHistoryRowCard(HistoryEntry entry, Sprite cardSprite)
    {
        var card = new GameObject("HistoryRow_" + entry.id, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
        card.transform.SetParent(historyListContent, false);
        var le = card.GetComponent<LayoutElement>();
        le.preferredHeight = 208f;
        le.minHeight = 208f;

        var bg = card.GetComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0.08f);
        if (cardSprite != null)
        {
            bg.sprite = cardSprite;
            bg.type = Image.Type.Sliced;
        }

        float textLeft = 20f;
        if (!string.IsNullOrEmpty(entry.thumbFile))
        {
            string thumbPath = Path.Combine(HistoryThumbsDir, entry.thumbFile);
            if (File.Exists(thumbPath))
            {
                try
                {
                    byte[] bytes = File.ReadAllBytes(thumbPath);
                    var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    if (tex.LoadImage(bytes))
                    {
                        loadedThumbTextures.Add(tex);
                        var thumbGo = new GameObject("Thumb", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                        thumbGo.transform.SetParent(card.transform, false);
                        var tRt = thumbGo.GetComponent<RectTransform>();
                        tRt.anchorMin = new Vector2(0f, 0.5f);
                        tRt.anchorMax = new Vector2(0f, 0.5f);
                        tRt.pivot = new Vector2(0f, 0.5f);
                        tRt.anchoredPosition = new Vector2(16f, 0f);
                        tRt.sizeDelta = new Vector2(116f, 172f);
                        var raw = thumbGo.GetComponent<RawImage>();
                        raw.texture = tex;
                        raw.raycastTarget = false;
                        textLeft = 148f;
                    }
                    else
                    {
                        Destroy(tex);
                    }
                }
                catch
                {
                }
            }
        }

        // Top line: mode + timestamp
        var metaGo = new GameObject("Meta", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        metaGo.transform.SetParent(card.transform, false);
        var mRt = metaGo.GetComponent<RectTransform>();
        mRt.anchorMin = new Vector2(0f, 1f);
        mRt.anchorMax = new Vector2(1f, 1f);
        mRt.pivot = new Vector2(0f, 1f);
        mRt.offsetMin = new Vector2(textLeft, -48f);
        mRt.offsetMax = new Vector2(-130f, -12f);
        var meta = metaGo.GetComponent<Text>();
        meta.font = UiFont();
        meta.fontSize = 24;
        meta.alignment = TextAnchor.MiddleLeft;
        meta.color = new Color(0.55f, 0.85f, 1f, 0.95f);
        meta.text = $"{entry.mode}  •  {entry.timestamp}";
        meta.raycastTarget = false;

        // Primary value in current units
        var valGo = new GameObject("Value", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        valGo.transform.SetParent(card.transform, false);
        var vRt = valGo.GetComponent<RectTransform>();
        vRt.anchorMin = new Vector2(0f, 1f);
        vRt.anchorMax = new Vector2(1f, 1f);
        vRt.pivot = new Vector2(0f, 1f);
        vRt.offsetMin = new Vector2(textLeft, -96f);
        vRt.offsetMax = new Vector2(-130f, -48f);
        var val = valGo.GetComponent<Text>();
        val.font = UiFont();
        val.fontSize = 36;
        val.fontStyle = FontStyle.Bold;
        val.alignment = TextAnchor.MiddleLeft;
        val.color = Color.white;
        val.text = units == UnitSystem.Metric ? entry.summaryMetric : entry.summaryImperial;
        val.raycastTarget = false;

        // Details line
        var detGo = new GameObject("Details", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        detGo.transform.SetParent(card.transform, false);
        var dRt = detGo.GetComponent<RectTransform>();
        dRt.anchorMin = new Vector2(0f, 1f);
        dRt.anchorMax = new Vector2(1f, 1f);
        dRt.pivot = new Vector2(0f, 1f);
        dRt.offsetMin = new Vector2(textLeft, -132f);
        dRt.offsetMax = new Vector2(-130f, -96f);
        var det = detGo.GetComponent<Text>();
        det.font = UiFont();
        det.fontSize = 23;
        det.alignment = TextAnchor.MiddleLeft;
        det.color = new Color(1f, 1f, 1f, 0.72f);
        det.text = entry.details ?? "";
        det.raycastTarget = false;

        // Editable note InputField
        var noteGo = new GameObject("NoteField", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        noteGo.transform.SetParent(card.transform, false);
        var nRt = noteGo.GetComponent<RectTransform>();
        nRt.anchorMin = new Vector2(0f, 0f);
        nRt.anchorMax = new Vector2(1f, 0f);
        nRt.pivot = new Vector2(0f, 0f);
        nRt.offsetMin = new Vector2(textLeft, 14f);
        nRt.offsetMax = new Vector2(-16f, 66f);
        var noteBg = noteGo.GetComponent<Image>();
        noteBg.color = new Color(0f, 0f, 0f, 0.35f);

        var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        phGo.transform.SetParent(noteGo.transform, false);
        var phRt = phGo.GetComponent<RectTransform>();
        phRt.anchorMin = Vector2.zero;
        phRt.anchorMax = Vector2.one;
        phRt.offsetMin = new Vector2(12f, 4f);
        phRt.offsetMax = new Vector2(-12f, -4f);
        var ph = phGo.GetComponent<Text>();
        ph.font = UiFont();
        ph.fontSize = 24;
        ph.fontStyle = FontStyle.Italic;
        ph.alignment = TextAnchor.MiddleLeft;
        ph.color = new Color(1f, 1f, 1f, 0.38f);
        ph.text = "Add note…";

        var nTxtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        nTxtGo.transform.SetParent(noteGo.transform, false);
        var ntRt = nTxtGo.GetComponent<RectTransform>();
        ntRt.anchorMin = Vector2.zero;
        ntRt.anchorMax = Vector2.one;
        ntRt.offsetMin = new Vector2(12f, 4f);
        ntRt.offsetMax = new Vector2(-12f, -4f);
        var nTxt = nTxtGo.GetComponent<Text>();
        nTxt.font = UiFont();
        nTxt.fontSize = 24;
        nTxt.alignment = TextAnchor.MiddleLeft;
        nTxt.color = Color.white;
        nTxt.supportRichText = false;

        var input = noteGo.GetComponent<InputField>();
        input.textComponent = nTxt;
        input.placeholder = ph;
        input.text = entry.note ?? "";
        string entryId = entry.id;
        input.onEndEdit.AddListener(valStr =>
        {
            UpdateHistoryNote(entryId, valStr);
        });

        // Delete button
        var delGo = CreateTopPillButton(card.transform, "DeleteButton", "Delete",
            new Vector2(-14f, -14f), new Vector2(110f, 54f), cardSprite, () => DeleteHistoryEntry(entryId));
        var delImg = delGo.GetComponent<Image>();
        if (delImg != null)
            delImg.color = new Color(0.65f, 0.16f, 0.16f, 0.85f);
        var delTxt = delGo.GetComponentInChildren<Text>(true);
        if (delTxt != null)
            delTxt.fontSize = 22;
    }

    void UpdateHistoryNote(string id, string newNote)
    {
        for (int i = 0; i < historyStore.entries.Count; i++)
        {
            if (historyStore.entries[i].id == id)
            {
                historyStore.entries[i].note = newNote ?? "";
                SaveHistoryToDisk();
                return;
            }
        }
    }

    void DeleteHistoryEntry(string id)
    {
        for (int i = 0; i < historyStore.entries.Count; i++)
        {
            if (historyStore.entries[i].id == id)
            {
                var thumb = historyStore.entries[i].thumbFile;
                historyStore.entries.RemoveAt(i);
                SaveHistoryToDisk();
                if (!string.IsNullOrEmpty(thumb))
                {
                    try
                    {
                        string path = Path.Combine(HistoryThumbsDir, thumb);
                        if (File.Exists(path))
                            File.Delete(path);
                    }
                    catch
                    {
                    }
                }
                RebuildHistoryList();
                return;
            }
        }
    }

    public void ExportHistoryCsv()
    {
        if (historyStore == null || historyStore.entries == null || historyStore.entries.Count == 0)
        {
            ShowTemporaryHint("No history to export");
            return;
        }

        StartCoroutine(ExportHistoryCsvRoutine());
    }

    IEnumerator ExportHistoryCsvRoutine()
    {
        string csvPath;
        try
        {
            string exportDir = Path.Combine(Application.temporaryCachePath, "exports");
            Directory.CreateDirectory(exportDir);
            csvPath = Path.Combine(exportDir, "ArMeasure_History.csv");

            var sb = new StringBuilder();
            sb.AppendLine("Timestamp,Mode,Metric,Imperial,Details,Note");
            for (int i = 0; i < historyStore.entries.Count; i++)
            {
                var e = historyStore.entries[i];
                sb.Append(CsvEscape(e.timestamp)).Append(',');
                sb.Append(CsvEscape(e.mode)).Append(',');
                sb.Append(CsvEscape(e.summaryMetric)).Append(',');
                sb.Append(CsvEscape(e.summaryImperial)).Append(',');
                sb.Append(CsvEscape(e.details)).Append(',');
                sb.AppendLine(CsvEscape(e.note));
            }

            File.WriteAllText(csvPath, sb.ToString(), new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Debug.LogError("[ArMeasure] CSV write failed: " + ex);
            ShowTemporaryHint("Couldn't write CSV");
            yield break;
        }

        string result = null;
        yield return AndroidShare.ShareFile(csvPath, "text/csv", "Export measurement history", r => result = r);
        if (result != "ok")
        {
            if (Application.isEditor)
                ShowTemporaryHint("CSV export is available on the phone");
            else
                ShowTemporaryHint(ShortShareHint(result));
        }
    }

    static string CsvEscape(string s)
    {
        if (string.IsNullOrEmpty(s))
            return "";
        bool needsQuotes = s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
        if (!needsQuotes)
            return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
