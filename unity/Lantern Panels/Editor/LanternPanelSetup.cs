// Lantern Panels menu: adds the Plex panel to a ProTV in the scene. MIT licence, see LICENSE.txt.
//
// VRChat worlds can only use web addresses that are baked in before upload, so the panel carries one address
// per button. They lead to the Lantern app on the visitor's own PC, so there's nothing to host.

using System.Collections.Generic;
using TMPro;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDKBase;
using VRC.Udon;

public class LanternPanelSetup : EditorWindow
{
    private const string PrefService = "LanternPanels.Address";
    private const string PrefSlots = "LanternPanels.Slots";
    private const int Commands = 48;

    private string serviceUrl;
    private int slots;
    private Vector2 scroll;

    internal const string OwnPc = "http://127.0.0.1:8787"; // the Lantern app on the visitor's own PC

    [MenuItem("Lantern Panels/Add Plex panel", false, 1)]
    public static void AddPlex() { Say(Plex()); }

    [MenuItem("Lantern Panels/Add ProTV to this scene", false, 20)]
    public static void AddTv() { Say(Tv()); }

    [MenuItem("Lantern Panels/Advanced: pairing address", false, 40)]
    public static void Open() { GetWindow<LanternPanelSetup>("Lantern Panels").minSize = new Vector2(420, 300); }

    [MenuItem("Lantern Panels/Read me", false, 60)]
    public static void Help() { EditorUtility.OpenWithDefaultApp(LanternFolder() + "/README.txt"); }

    internal static void Say(string s) { Debug.Log("Lantern Panels: " + s); EditorUtility.DisplayDialog("Lantern Panels", s, "OK"); }

    internal const string NoTv = "There's no ProTV in this scene yet.\n\nIf ProTV is installed, choose Lantern Panels > Add ProTV to this scene. If not, add the ArchiTech repository (https://vpm.techanon.dev/index.json) in the VRChat Creator Companion or ALCOM, add ProTV to this project, and try again.";

    /// The TV to use: the selected one, or the first in the scene.
    internal static Component SceneTv()
    {
        Component tv = Selection.activeGameObject != null && Selection.activeGameObject.scene.IsValid() ? FindTvManager(Selection.activeGameObject) : null;
        if (tv != null) return tv;
        foreach (GameObject g in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            foreach (Component c in g.GetComponentsInChildren<Component>(true))
                if (c != null && c.GetType().Name == "TVManager") return c;
        return null;
    }

    internal static string NotReady(System.Type script)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return "Stop play mode first.";
        // The panels' text needs TextMeshPro's default font, which a new project doesn't have yet.
        if (TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
        {
            EditorApplication.ExecuteMenuItem("Window/TextMeshPro/Import TMP Essential Resources");
            return "TextMeshPro isn't set up in this project yet. In the window that just opened, press Import TMP Essentials, then try again.";
        }
        EnsureProgramAsset(script);
        return null;
    }

    public static string Tv()
    {
        if (SceneTv() != null) return "This scene already has a ProTV.";
        string path = FindProTvPrefab(); if (path == null) return NoTv.Replace("If ProTV is installed, choose Lantern Panels > Add ProTV to this scene. If not, add", "Add");
        var tv = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        Undo.RegisterCreatedObjectUndo(tv, "Add ProTV");
        Vector3 at = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero; at.y = 0; tv.transform.position = at;
        Selection.activeGameObject = tv;
        return "ProTV is in the scene. Now add the panels.";
    }

    public static string Plex()
    {
        string why = NotReady(typeof(LanternPlexPanel)); if (why != null) return why;
        Component tv = SceneTv(); if (tv == null) return NoTv;
        LanternPanelSetup w = CreateInstance<LanternPanelSetup>();
        try
        {
            w.OnEnable(); why = w.Validate(); if (why != null) return why;
            GameObject made = w.CreateForProTv(tv, tv.transform);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(made.scene);
            Selection.activeGameObject = made; EditorGUIUtility.PingObject(made);
            return "The Plex panel is beside your ProTV. Move it wherever suits your world.\n\nTo connect, people need the free Lantern app open on the same PC as VRChat, and Allow Untrusted URLs on in VRChat's settings.";
        }
        catch (System.Exception e)
        {
            Debug.LogException(e); if (created != null) DestroyImmediate(created);
            return "Couldn't add the Plex panel: " + e.Message + "\n\nThe Console has details. Nothing was left in the scene.";
        }
        finally { created = null; DestroyImmediate(w); }
    }

    /// ProTV's ready-made TV prefab. "Simple (ProTV)" is the plain screen with controls; any other
    /// prefab with a TVManager in the ProTV package will do if a future version renames it.
    private static string FindProTvPrefab()
    {
        string fallback = null;
        foreach (string guid in AssetDatabase.FindAssets("ProTV t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.Replace('\\', '/').Contains("architech")) continue;
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name == "Simple (ProTV)") return path;
            if (fallback == null)
            {
                GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go != null && FindTvManager(go) != null && !name.Contains("Micro")) fallback = path;
            }
        }
        return fallback;
    }

    private void OnEnable()
    {
        serviceUrl = EditorPrefs.GetString(PrefService, OwnPc);
        slots = EditorPrefs.GetInt(PrefSlots, 1000);
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Pairing address", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Leave this alone unless you host your own Lantern pairing service.\n\n" + OwnPc + " is the Lantern app on each visitor's own PC, so there's nothing to host. It can't be reached from Quest.", MessageType.Info);
        EditorGUI.BeginChangeCheck();
        serviceUrl = EditorGUILayout.TextField("Address", serviceUrl);
        slots = EditorGUILayout.IntField(new GUIContent("Slots", "Must match SLOTS on the service (default 1000)."), slots);
        if (EditorGUI.EndChangeCheck()) { EditorPrefs.SetString(PrefService, serviceUrl); EditorPrefs.SetInt(PrefSlots, slots); }
        string problem = Validate();
        if (problem != null) EditorGUILayout.HelpBox(problem, MessageType.Warning);
        if (GUILayout.Button("Back to the visitor's own PC")) { GUI.FocusControl(null); serviceUrl = OwnPc; slots = 1000; EditorPrefs.SetString(PrefService, serviceUrl); EditorPrefs.SetInt(PrefSlots, slots); }
        using (new EditorGUI.DisabledScope(problem != null))
            if (GUILayout.Button("Update the Plex panels in this scene", GUILayout.Height(28))) UpdateAll();
        EditorGUILayout.EndScrollView();
    }

    private string Validate()
    {
        if (string.IsNullOrWhiteSpace(serviceUrl) || serviceUrl.Trim() == "https://") return "Enter your pairing service address, e.g. https://lantern.example.com";
        if (!System.Uri.TryCreate(serviceUrl.Trim(), System.UriKind.Absolute, out System.Uri u) || (u.Scheme != "https" && u.Scheme != "http"))
            return "That isn't a valid address. It should look like https://lantern.example.com";
        if (slots < 1 || slots > 5000) return "Slots should be between 1 and 5000.";
        return null;
    }

    private string Base() { return serviceUrl.Trim().TrimEnd('/'); }

    // ------------------------------------------------------------ baking

    private void Bake(LanternPlexPanel lp)
    {
        Undo.RecordObject(lp, "Update Lantern addresses");
        string b = Base();
        lp.pairUrl = new VRCUrl(b + "/w/pair");
        lp.viewUrl = new VRCUrl(b + "/w/view");
        lp.unpairUrl = new VRCUrl(b + "/w/unpair");
        lp.cmdUrls = new VRCUrl[Commands];
        for (int i = 0; i < Commands; i++) lp.cmdUrls[i] = new VRCUrl(b + "/w/cmd/" + i);
        lp.playUrls = new VRCUrl[slots];
        for (int i = 0; i < slots; i++) lp.playUrls[i] = new VRCUrl(b + "/play/" + i + ".mp4");
        lp.searchUrl = new VRCUrl(b + "/w/s/");
        EditorUtility.SetDirty(lp);
        PrefabUtility.RecordPrefabInstancePropertyModifications(lp);
    }

    private void UpdateAll()
    {
        LanternPlexPanel[] all = FindObjectsByType<LanternPlexPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (LanternPlexPanel lp in all) Bake(lp);
        EditorUtility.DisplayDialog("Lantern Panels", all.Length == 0 ? "No Plex panels in this scene yet." : "Updated " + all.Length + " Plex panel(s) to " + Base() + ".", "OK");
    }

    // ------------------------------------------------------------ program asset

    /// UdonSharp needs a program asset next to each behaviour script.
    internal static void EnsureProgramAsset(System.Type type)
    {
        MonoScript script = null;
        foreach (string guid in AssetDatabase.FindAssets(type.Name + " t:MonoScript"))
        {
            MonoScript s = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
            if (s != null && s.GetClass() == type) script = s;
        }
        if (script == null) return;
        foreach (string guid in AssetDatabase.FindAssets("t:UdonSharpProgramAsset"))
        {
            UdonSharpProgramAsset a = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (a != null && a.sourceCsScript == script) return;
        }
        UdonSharpProgramAsset asset = CreateInstance<UdonSharpProgramAsset>();
        asset.sourceCsScript = script;
        AssetDatabase.CreateAsset(asset, System.IO.Path.ChangeExtension(AssetDatabase.GetAssetPath(script), ".asset"));
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------ building

    internal static readonly Color Ink950 = Hex("#0a0f14");
    internal static readonly Color Ink900 = Hex("#0e151c");
    internal static readonly Color Ink800 = Hex("#17222d");
    private static readonly Color Ink750 = Hex("#1d2a37");
    internal static readonly Color Chalk = Hex("#eef3f6");
    internal static readonly Color ChalkDim = Hex("#b3c0ca");
    internal static readonly Color Amber = Hex("#f0a13a");
    internal static readonly Color AmberSoft = Hex("#ffcf8a");
    private static readonly Color DarkText = Hex("#201302");

    private static Color Hex(string h)
    {
        ColorUtility.TryParseHtmlString(h, out Color c);
        return c;
    }

    private static GameObject created; // the root being built, removed if building fails

    /// ProTV's main script, found by name so Lantern doesn't need ProTV to compile.
    internal static Component FindTvManager(GameObject go)
    {
        foreach (Component c in go.GetComponentsInChildren<Component>(true))
            if (c != null && c.GetType().Name == "TVManager") return c;
        foreach (Component c in go.GetComponentsInParent<Component>(true))
            if (c != null && c.GetType().Name == "TVManager") return c;
        return null;
    }

    /// The Plex panel (connect / code / browse / detail views), wired to lp.
    private static void BuildPanel(GameObject root, LanternPlexPanel lp, UdonBehaviour ub, Vector3 localPos)
    {
        RectTransform panel = WorldCanvas(root, "Plex Panel", new Vector2(1000, 1800), localPos);
        Panel(panel, 0, 0, 1000, 1800, Ink900);
        Panel(panel, 0, 0, 1000, 100, Ink800);
        TextMeshProUGUI header = Label(panel, "Lantern · Plex", 24, 15, 540, 70, 40, Chalk, TextAlignmentOptions.MidlineLeft);
        header.overflowMode = TextOverflowModes.Ellipsis;
        TextMeshProUGUI status = Label(panel, "", 24, 1690, 952, 100, 26, AmberSoft, TextAlignmentOptions.TopLeft);

        // connect view
        RectTransform connect = Group(panel, "Connect View");
        Label(connect, "Watch your Plex here", 40, 260, 920, 90, 54, Chalk, TextAlignmentOptions.Center);
        Label(connect, "1. Open the free <b>Lantern</b> app on this PC and sign in to Plex. No app yet? Press <b>Get the free app</b>.\n\n2. Press <b>Connect Plex</b> below.\n\n3. Type the code it shows into the app.", 60, 400, 880, 470, 34, ChalkDim, TextAlignmentOptions.TopLeft);
        Btn(connect, ub, "ConnectPressed", "Connect Plex", 100, 900, 800, 170, true);
        Label(connect, "Everyone here will see what you play. Films that aren't H.264/AAC MP4 are converted by Plex as they play.", 60, 1230, 880, 120, 28, ChalkDim, TextAlignmentOptions.Center);

        Btn(connect, ub, "GetAppPressed", "Get the free app", 100, 1095, 800, 110, false);
        AddAppLink(connect, lp);

        // code view
        RectTransform code = Group(panel, "Code View");
        Label(code, "In the Lantern app on your PC, enter:", 40, 360, 920, 80, 38, ChalkDim, TextAlignmentOptions.Center);
        TextMeshProUGUI codeText = Label(code, "", 40, 480, 920, 220, 130, AmberSoft, TextAlignmentOptions.Center);
        Label(code, "This updates by itself once the code is entered. Codes last 10 minutes.", 80, 760, 840, 120, 30, ChalkDim, TextAlignmentOptions.Center);
        Btn(code, ub, "DisconnectPressed", "Cancel", 300, 950, 400, 110, false);

        // browse view
        RectTransform browse = Group(panel, "Browse View");
        Btn(browse, ub, "DisconnectPressed", "Disconnect", 800, 20, 180, 60, false).fontSize = 24;
        var libButtons = new GameObject[8];
        var libTexts = new TextMeshProUGUI[8];
        for (int i = 0; i < 8; i++)
        {
            int col = i % 4, row = i / 4;
            libTexts[i] = Btn(browse, ub, "Lib" + i, "", 20 + col * 242, 115 + row * 72, 230, 62, false);
            libTexts[i].fontSize = 26;
            libButtons[i] = libTexts[i].transform.parent.gameObject;
        }
        TextMeshProUGUI where = Label(browse, "", 24, 265, 760, 50, 26, ChalkDim, TextAlignmentOptions.MidlineLeft);
        Btn(browse, ub, "BackPressed", "‹ Back", 800, 262, 180, 56, false).fontSize = 26;
        var itemButtons = new GameObject[20];
        var itemTexts = new TextMeshProUGUI[20];
        for (int i = 0; i < 20; i++)
        {
            itemTexts[i] = Btn(browse, ub, "Item" + i, "", 20, 330 + i * 63, 960, 58, false);
            itemTexts[i].fontSize = 28;
            itemTexts[i].alignment = TextAlignmentOptions.MidlineLeft;
            itemTexts[i].margin = new Vector4(16, 0, 16, 0);
            itemTexts[i].enableWordWrapping = false;
            itemTexts[i].overflowMode = TextOverflowModes.Ellipsis;
            itemButtons[i] = itemTexts[i].transform.parent.gameObject;
        }
        Btn(browse, ub, "PrevPagePressed", "‹ Prev", 20, 1600, 220, 76, false);
        TextMeshProUGUI pageText = Label(browse, "", 260, 1600, 480, 76, 30, ChalkDim, TextAlignmentOptions.Center);
        Btn(browse, ub, "NextPagePressed", "Next ›", 760, 1600, 220, 76, false);

        // detail view
        RectTransform detail = Group(panel, "Detail View");
        TextMeshProUGUI detailTitle = Label(detail, "", 40, 160, 920, 200, 48, Chalk, TextAlignmentOptions.TopLeft);
        TextMeshProUGUI detailInfo = Label(detail, "", 40, 380, 920, 460, 32, ChalkDim, TextAlignmentOptions.TopLeft);
        DetailButtons(detail, ub);
        AddLockButton(panel, lp, ub);
        AddLinkRow(detail, lp);
        lp.browseView = browse.gameObject;
        lp.itemButtons = itemButtons;
        AddSearchRow(lp, ub);


        lp.connectView = connect.gameObject;
        lp.codeView = code.gameObject;
        lp.browseView = browse.gameObject;
        lp.detailView = detail.gameObject;
        lp.headerText = header;
        lp.statusText = status;
        lp.codeText = codeText;
        lp.pageText = pageText;
        lp.whereText = where;
        lp.detailTitle = detailTitle;
        lp.detailInfo = detailInfo;
        lp.libButtons = libButtons;
        lp.libTexts = libTexts;
        lp.itemButtons = itemButtons;
        lp.itemTexts = itemTexts;
        code.gameObject.SetActive(false);
        browse.gameObject.SetActive(false);
        detail.gameObject.SetActive(false);
    }

    internal static void PlaceBeside(Transform root, Transform near)
    {
        // Beside the TV's visible parts (screen, frame), at their height; move it wherever suits the world.
        root.SetPositionAndRotation(near.position, near.rotation);
        Renderer[] rs = near.GetComponentsInChildren<Renderer>(false);
        if (rs.Length > 0)
        {
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            // Right-hand edge of the TV along its own right direction, plus a small gap.
            float halfWidth = Vector3.Dot(b.extents, new Vector3(Mathf.Abs(near.right.x), Mathf.Abs(near.right.y), Mathf.Abs(near.right.z)));
            root.position = b.center + near.right * (halfWidth + 0.6f);
        }
    }

    private GameObject CreateForProTv(Component tvManager, Transform near)
    {
        UdonBehaviour tvUdon = null;
        if (tvManager is UdonSharpBehaviour usb) tvUdon = UdonSharpEditorUtility.GetBackingUdonBehaviour(usb);
        if (tvUdon == null) tvUdon = tvManager.GetComponent<UdonBehaviour>();
        if (tvUdon == null) throw new System.Exception("That ProTV's TVManager has no Udon behaviour. Is ProTV set up correctly?");

        GameObject root = new GameObject("Lantern Plex Panel");
        created = root;
        Undo.RegisterCreatedObjectUndo(root, "Add Lantern Plex panel to ProTV");
        PlaceBeside(root.transform, near);

        LanternPlexPanel lp = UdonSharpUndo.AddComponent<LanternPlexPanel>(root);
        UdonBehaviour ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(lp);
        lp.proTV = tvUdon;
        BuildPanel(root, lp, ub, Vector3.zero);
        Bake(lp);
        return root;
    }

    // ------------------------------------------------------------ helpers

    /// The Lantern folder, wherever it was imported to (e.g. Assets/Lantern or Assets/Something/Lantern).
    private static string LanternFolder()
    {
        foreach (string guid in AssetDatabase.FindAssets("LanternPanelSetup t:MonoScript"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid); // .../Lantern Panels/Editor/LanternPanelSetup.cs
            string editorDir = System.IO.Path.GetDirectoryName(path);
            string lanternDir = System.IO.Path.GetDirectoryName(editorDir);
            if (!string.IsNullOrEmpty(lanternDir)) return lanternDir.Replace('\\', '/');
        }
        return "Assets";
    }

    private static GameObject Child(GameObject parent, string name)
    {
        GameObject g = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(g, "Add Lantern panel");
        g.transform.SetParent(parent.transform, false);
        return g;
    }

    internal static RectTransform WorldCanvas(GameObject root, string name, Vector2 size, Vector3 localPos)
    {
        GameObject g = Child(root, name);
        g.layer = 0; // Default: VRChat's laser pointer ignores the UI layer
        Canvas c = g.AddComponent<Canvas>();
        c.renderMode = RenderMode.WorldSpace;
        g.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
        g.AddComponent<GraphicRaycaster>();
        RectTransform rt = (RectTransform)g.transform;
        rt.sizeDelta = size;
        rt.localPosition = localPos;
        rt.localScale = Vector3.one * 0.001f;
        g.AddComponent<VRCUiShape>();
        return rt;
    }

    internal static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        GameObject g = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(g, "Add Lantern panel");
        g.layer = 0;
        RectTransform rt = (RectTransform)g.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    internal static RectTransform Group(RectTransform parent, string name)
    {
        RectTransform rt = Rect(parent, name, 0, 0, parent.sizeDelta.x, parent.sizeDelta.y);
        return rt;
    }

    internal static Image Panel(RectTransform parent, float x, float y, float w, float h, Color color)
    {
        Image img = Rect(parent, "Background", x, y, w, h).gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    internal static TextMeshProUGUI Label(RectTransform parent, string text, float x, float y, float w, float h, float size, Color color, TextAlignmentOptions align)
    {
        TextMeshProUGUI t = Rect(parent, "Text", x, y, w, h).gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.richText = true;
        t.raycastTarget = false;
        return t;
    }

    /// A button that calls a public method on the player. Returns its label.
    /// The film page's button: Back. (The link box above it is how everyone gets the film.)
    internal static void DetailButtons(RectTransform detail, UdonBehaviour ub)
    {
        Btn(detail, ub, "BackPressed", "‹ Back to list", 40, 1170, 920, 100, false);
    }

    /// Lock button in the panel's header: the connected person chooses "Locked" (only them) or
    /// "Open to all" (anyone can browse and get a film's link).
    internal static void AddLockButton(RectTransform panel, LanternPlexPanel lp, UdonBehaviour ub)
    {
        TextMeshProUGUI t = Btn(panel, ub, "LockPressed", "Locked", LockX, 20, LockW, 60, false);
        t.fontSize = 26;
        lp.lockText = t;
    }

    // The lock sits left of Disconnect (800–980) in the header; the server name gets the rest.
    const float LockX = 580, LockW = 200;

    /// Puts the lock beside Disconnect instead of over it, and keeps the header text clear of both.
    internal static bool PlaceLock(LanternPlexPanel lp)
    {
        if (lp.lockText == null) return false;
        bool changed = false;
        RectTransform btn = (RectTransform)lp.lockText.transform.parent;
        Vector2 pos = new Vector2(LockX, -20), size = new Vector2(LockW, 60);
        if (btn.anchoredPosition != pos || btn.sizeDelta != size)
        {
            Undo.RecordObject(btn, "Move lock");
            btn.anchoredPosition = pos;
            btn.sizeDelta = size;
            RectTransform label = (RectTransform)lp.lockText.transform;
            Undo.RecordObject(label, "Move lock");
            label.sizeDelta = size;
            lp.lockText.fontSize = 26;
            changed = true;
        }
        if (lp.headerText != null)
        {
            RectTransform h = (RectTransform)lp.headerText.transform;
            if (h.sizeDelta.x > 540)
            {
                Undo.RecordObject(h, "Header width");
                h.sizeDelta = new Vector2(540, h.sizeDelta.y);
                lp.headerText.overflowMode = TextOverflowModes.Ellipsis;
                changed = true;
            }
        }
        return changed;
    }

    /// The link box on the film page: a big, clickable text box that fills with the film's link as
    /// soon as the film opens, for anyone to select and copy into the TV.
    /// The library page's search box. It is VRChat's URL box (typed text can only leave a world as part
    /// of an address), so it starts with the service's /w/s/ address and people type after it. The 20
    /// list rows are made a little shorter to fit it above the page buttons.
    internal static void AddSearchRow(LanternPlexPanel lp, UdonBehaviour ub)
    {
        RectTransform browse = (RectTransform)lp.browseView.transform;
        Transform old = browse.Find("Search Row");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        if (lp.itemButtons != null)
            for (int i = 0; i < lp.itemButtons.Length; i++)
            {
                if (lp.itemButtons[i] == null) continue;
                RectTransform it = (RectTransform)lp.itemButtons[i].transform;
                Undo.RecordObject(it, "Add search");
                it.anchoredPosition = new Vector2(it.anchoredPosition.x, -(330 + i * 56));
                it.sizeDelta = new Vector2(it.sizeDelta.x, 52);
            }

        RectTransform row = Rect(browse, "Search Row", 20, 1458, 960, 136);
        Image frame = Rect(row, "Search Frame", 0, 0, 960, 84).gameObject.AddComponent<Image>();
        frame.color = AmberSoft;
        frame.raycastTarget = false;
        RectTransform fieldRt = Rect(row, "Search Field", 3, 3, 954, 78);
        Image bg = fieldRt.gameObject.AddComponent<Image>();
        bg.color = Ink950;
        RectTransform textRt = Rect(fieldRt, "Text", 18, 0, 918, 78);
        Text text = textRt.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 30;
        text.color = Chalk;
        text.alignment = TextAnchor.MiddleLeft;
        text.supportRichText = false;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        VRCUrlInputField field = fieldRt.gameObject.AddComponent<VRCUrlInputField>();
        field.textComponent = text;
        field.targetGraphic = bg;
        field.lineType = VRCUrlInputField.LineType.SingleLine;
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        UnityEventTools.AddStringPersistentListener(field.onEndEdit, new UnityAction<string>(ub.SendCustomEvent), "SearchEntered");
        Label(row, "<b>Search:</b> type after the last <b>/</b>, then press Enter", 0, 92, 960, 40, 26, ChalkDim, TextAlignmentOptions.MidlineLeft);
        lp.searchField = field;
        EditorUtility.SetDirty(lp);
    }

    /// The app's download address in a box to copy (VRChat worlds can't open a web browser). Hidden until asked for.
    private static void AddAppLink(RectTransform connect, LanternPlexPanel lp)
    {
        RectTransform row = Rect(connect, "App Link Row", 40, 1370, 920, 300);
        Label(row, "Lantern app, free on Booth", 0, 0, 920, 56, 34, AmberSoft, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
        Image frame = Rect(row, "Link Frame", 0, 64, 920, 116).gameObject.AddComponent<Image>();
        frame.color = Amber;
        frame.raycastTarget = false;
        RectTransform fieldRt = Rect(row, "Link Field", 4, 68, 912, 108);
        Image bg = fieldRt.gameObject.AddComponent<Image>();
        bg.color = Ink950;
        Text text = Rect(fieldRt, "Text", 22, 0, 868, 108).gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 36;
        text.color = Chalk;
        text.alignment = TextAnchor.MiddleCenter;
        text.supportRichText = false;
        text.raycastTarget = false;
        InputField field = fieldRt.gameObject.AddComponent<InputField>();
        field.textComponent = text;
        field.targetGraphic = bg;
        field.lineType = InputField.LineType.SingleLine;
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        field.selectionColor = new Color(Amber.r, Amber.g, Amber.b, 0.45f);
        field.caretColor = AmberSoft;
        field.customCaretColor = true;
        field.text = lp.appLink;
        Label(row, "Click the box, press Ctrl+A then Ctrl+C,\nthen paste it into your web browser.", 0, 192, 920, 80, 28, Chalk, TextAlignmentOptions.Center);
        lp.appLinkField = field;
        lp.appLinkRow = row.gameObject;
        row.gameObject.SetActive(false);
    }

    internal static void AddLinkRow(RectTransform detail, LanternPlexPanel lp)
    {
        RectTransform row = Rect(detail, "Link Row", 40, 850, 920, 300);
        Label(row, "Link for the TV", 0, 0, 920, 56, 38, AmberSoft, TextAlignmentOptions.MidlineLeft).fontStyle = FontStyles.Bold;
        // Amber frame around the box so it stands out.
        Image frame = Rect(row, "Link Frame", 0, 64, 920, 136).gameObject.AddComponent<Image>();
        frame.color = Amber;
        frame.raycastTarget = false;
        RectTransform fieldRt = Rect(row, "Link Field", 4, 68, 912, 128);
        Image bg = fieldRt.gameObject.AddComponent<Image>();
        bg.color = Ink950;
        RectTransform textRt = Rect(fieldRt, "Text", 22, 0, 868, 128);
        Text text = textRt.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 34;
        text.color = Chalk;
        text.alignment = TextAnchor.MiddleLeft;
        text.supportRichText = false;
        text.raycastTarget = false;
        InputField field = fieldRt.gameObject.AddComponent<InputField>();
        field.textComponent = text;
        field.targetGraphic = bg;
        field.lineType = InputField.LineType.SingleLine;
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        lp.linkField = field;
        lp.linkRow = row.gameObject;
        MakeLinkFieldUsable(lp);
        if (field.placeholder is Text ph) ph.fontSize = 32;
        Label(row, BoxHintText, 0, 212, 920, 80, 30, Chalk, TextAlignmentOptions.Center).gameObject.name = "BoxHint";
    }

    /// VRChat asks world UI to use its super-sampled UI material (sharper text in VR); Unity's plain
    /// UI shader triggers an alert in the SDK. Applies it to the panel's images and text boxes.
    internal static bool SuperSampleUi(LanternPlexPanel lp)
    {
        if (lp.detailView == null || lp.detailView.transform.parent == null) return false;
        return SuperSampleUi(lp.detailView.transform.parent);
    }

    internal static bool SuperSampleUi(Transform canvas)
    {
        Material ss = null;
        foreach (string guid in AssetDatabase.FindAssets("VRCSuperSampledUIMaterial t:Material"))
        {
            ss = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (ss != null) break;
        }
        if (ss == null) return false;
        bool changed = false;
        foreach (Graphic g in canvas.GetComponentsInChildren<Graphic>(true))
        {
            if (g is TMPro.TMP_Text) continue; // TextMeshPro has its own shader
            if (g.material != g.defaultMaterial && g.material != Canvas.GetDefaultCanvasMaterial()) continue;
            Undo.RecordObject(g, "Super-sampled UI");
            g.material = ss;
            EditorUtility.SetDirty(g);
            changed = true;
        }
        return changed;
    }

    /// Gives older panels the current film page: no Copy link button, the big link box, Back below.
    internal static bool UpdateFilmPage(LanternPlexPanel lp, UdonBehaviour ub, bool inScene)
    {
        if (lp.detailView == null) return false;
        RectTransform detail = (RectTransform)lp.detailView.transform;
        Transform copy = detail.Find("CopyLinkPressed");
        Transform row = detail.Find("Link Row");
        bool current = (copy == null || !copy.gameObject.activeSelf) && row != null && row.Find("Link Frame") != null;
        if (current) return false;
        var olds = new List<Transform>();
        foreach (Transform c in detail)
            if (c.name == "CopyLinkPressed" || c.name == "CopyHint" || c.name == "Link Row" || c.name == "BackPressed" || c.name == "PlaySelectedPressed") olds.Add(c);
        foreach (Transform t in olds)
        {
            if (inScene && PrefabUtility.IsPartOfPrefabInstance(t.gameObject)) { Undo.RecordObject(t.gameObject, "Hide old"); t.gameObject.SetActive(false); }
            else if (inScene) Undo.DestroyObjectImmediate(t.gameObject);
            else Object.DestroyImmediate(t.gameObject);
        }
        AddLinkRow(detail, lp);
        DetailButtons(detail, ub);
        EditorUtility.SetDirty(lp);
        return true;
    }

    const string CopyHintText = "Copy link puts it on the connected PC's clipboard. Anyone can copy it from the box.";
    const string BoxHintText = "Click the box, press Ctrl+A then Ctrl+C,\nthen paste it into the TV's URL bar.";
    const string BoxPlaceholderText = "The film's link appears here";

    /// Current wording for the film page (older panels said only the clipboard way).
    internal static bool UpdateHints(LanternPlexPanel lp)
    {
        bool changed = false;
        void Set(TextMeshProUGUI t, string text)
        {
            if (t == null || t.text == text) return;
            Undo.RecordObject(t, "Panel wording");
            t.text = text;
            EditorUtility.SetDirty(t);
            changed = true;
        }
        if (lp.detailView != null)
            foreach (Transform c in lp.detailView.transform)
            {
                TextMeshProUGUI t = c.GetComponent<TextMeshProUGUI>();
                if (t != null && c.gameObject.activeSelf && (c.name == "CopyHint" || t.text.StartsWith("Puts the link on your PC"))) Set(t, CopyHintText);
            }
        if (lp.linkRow != null)
            foreach (Transform c in lp.linkRow.transform)
            {
                TextMeshProUGUI t = c.GetComponent<TextMeshProUGUI>();
                if (t != null) Set(t, BoxHintText);
            }
        if (lp.linkField != null && lp.linkField.placeholder is Text ph && ph.text != BoxPlaceholderText)
        {
            Undo.RecordObject(ph, "Panel wording");
            ph.text = BoxPlaceholderText;
            EditorUtility.SetDirty(ph);
            changed = true;
        }
        return changed;
    }

    /// The link box as a normal, clickable text box (VRChat won't let people select text in a
    /// read-only one), with a hint while it's empty.
    internal static bool MakeLinkFieldUsable(LanternPlexPanel lp)
    {
        InputField field = lp.linkField;
        if (field == null) return false;
        bool changed = false;
        if (field.readOnly) { Undo.RecordObject(field, "Link box"); field.readOnly = false; changed = true; }
        field.selectionColor = new Color(Amber.r, Amber.g, Amber.b, 0.45f);
        field.caretColor = AmberSoft;
        field.customCaretColor = true;
        if (field.placeholder == null)
        {
            RectTransform phRt = Rect(field.transform, "Placeholder", 18, 0, 884, 80);
            Text ph = phRt.gameObject.AddComponent<Text>();
            ph.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            ph.fontSize = 26;
            ph.fontStyle = FontStyle.Italic;
            ph.color = new Color(ChalkDim.r, ChalkDim.g, ChalkDim.b, 0.6f);
            ph.alignment = TextAnchor.MiddleLeft;
            ph.raycastTarget = false;
            ph.text = BoxPlaceholderText;
            field.placeholder = ph;
            changed = true;
        }
        if (lp.linkRow != null && !lp.linkRow.activeSelf) { Undo.RecordObject(lp.linkRow, "Link box"); lp.linkRow.SetActive(true); changed = true; }
        if (changed) EditorUtility.SetDirty(field);
        return changed;
    }

    internal static TextMeshProUGUI Btn(RectTransform parent, UdonBehaviour ub, string method, string label, float x, float y, float w, float h, bool primary)
    {
        RectTransform rt = Rect(parent, method, x, y, w, h);
        Image img = rt.gameObject.AddComponent<Image>();
        img.color = Color.white;
        Button b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        ColorBlock cb = b.colors;
        cb.normalColor = primary ? Amber : Ink750;
        cb.highlightedColor = primary ? AmberSoft : Ink800 * 1.6f;
        cb.pressedColor = primary ? Amber * 0.8f : Ink950;
        cb.selectedColor = cb.normalColor;
        cb.colorMultiplier = 1;
        b.colors = cb;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        UnityEventTools.AddStringPersistentListener(b.onClick, new UnityAction<string>(ub.SendCustomEvent), method);
        TextMeshProUGUI t = Label(rt, label, 0, 0, w, h, Mathf.Min(48, h * 0.42f), primary ? DarkText : Chalk, TextAlignmentOptions.Center);
        t.fontStyle = primary ? FontStyles.Bold : FontStyles.Normal;
        return t;
    }
}

/// Creates the UdonSharp program assets as soon as the package is imported, so they're compiled before the panels are added.
[InitializeOnLoad]
public static class LanternPanelsBootstrap
{
    static LanternPanelsBootstrap()
    {
        EditorApplication.delayCall += () => { LanternPanelSetup.EnsureProgramAsset(typeof(LanternPlexPanel)); LanternPanelSetup.EnsureProgramAsset(typeof(LanternYouTubeSearch)); };
    }
}
