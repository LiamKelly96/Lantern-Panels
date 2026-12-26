// Lantern Panels menu: adds the YouTube panel to a ProTV in the scene. MIT licence, see LICENSE.txt.
//
// Searches go to api.u2b.cx, a free public service that isn't part of Lantern. Every world gets its own set of
// addresses there, so worlds don't use up each other's.
using System.Collections.Generic;
using TMPro;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDKBase;
using VRC.Udon;
using W = LanternPanelSetup;

public static class LanternYouTubePanelSetup
{
    [MenuItem("Lantern Panels/Add YouTube panel", false, 2)]
    public static void Add() { W.Say(AddToScene()); }

    const int Size = 2000; // spare addresses: enough for about 90 searches before the oldest are used again

    public static string AddToScene()
    {
        string why = W.NotReady(typeof(LanternYouTubeSearch)); if (why != null) return why;
        Component tv = W.SceneTv(); if (tv == null) return W.NoTv;
        UdonBehaviour udon = tv is UdonSharpBehaviour u ? UdonSharpEditorUtility.GetBackingUdonBehaviour(u) : tv.GetComponent<UdonBehaviour>();
        if (udon == null) return "That ProTV's TVManager has no Udon behaviour. Is ProTV set up correctly?";
        GameObject o = null;
        try
        {
            o = Build(); LanternYouTubeSearch yt = o.GetComponent<LanternYouTubeSearch>();
            Undo.RegisterCreatedObjectUndo(o, "Add YouTube panel");
            yt.tv = udon; BakePool(yt, null);
            LanternPlexPanel plex = Object.FindObjectOfType<LanternPlexPanel>(true);
            if (plex != null && plex.browseView != null)
            {
                // beside the Plex panel, the same size
                var p = (RectTransform)plex.browseView.transform.parent;
                o.transform.SetPositionAndRotation(p.position + p.right * (p.sizeDelta.x * p.lossyScale.x + 0.06f), p.rotation); o.transform.localScale = Vector3.one * (p.lossyScale.x / 0.001f);
            }
            else W.PlaceBeside(o.transform, tv.transform);
            UdonSharpEditorUtility.CopyProxyToUdon(yt);
            EditorSceneManager.MarkSceneDirty(o.scene); Selection.activeGameObject = o; EditorGUIUtility.PingObject(o);
            return "The YouTube panel is in the scene, playing on " + tv.name + ". Move it wherever suits your world.\n\nAnyone can use it, without the Lantern app. People need Allow Untrusted URLs on in VRChat's settings.";
        }
        catch (System.Exception e)
        {
            Debug.LogException(e); if (o != null) Object.DestroyImmediate(o);
            return "Couldn't add the YouTube panel: " + e.Message + "\n\nThe Console has details. Nothing was left in the scene.";
        }
    }

    /// Every world gets its own set of addresses, so worlds don't use up each other's.
    static void BakePool(LanternYouTubeSearch yt, string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            name = "lantern-";
            var r = new System.Random();
            for (int i = 0; i < 6; i++) name += (char)('a' + r.Next(26));
            name += Size;
        }
        yt.searchUrl = new VRCUrl("https://api.u2b.cx/search?pool=" + name + "&thumbnails=1&input=Search YouTube → ");
        yt.pool = new VRCUrl[Size];
        for (int i = 0; i < Size; i++) yt.pool[i] = new VRCUrl("https://api.u2b.cx/vrcurl/" + name + "/" + i);
        Changed(yt);
    }

    static void Changed(Object o)
    {
        EditorUtility.SetDirty(o);
        if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
    }

    // ------------------------------------------------------------ building

    internal static GameObject Build()
    {
        W.EnsureProgramAsset(typeof(LanternYouTubeSearch));
        var root = new GameObject("Lantern YouTube Panel");
        LanternYouTubeSearch yt = UdonSharpUndo.AddComponent<LanternYouTubeSearch>(root);
        UdonBehaviour ub = UdonSharpEditorUtility.GetBackingUdonBehaviour(yt);
        RectTransform p = W.WorldCanvas(root, "YouTube Panel", new Vector2(1000, 1800), Vector3.zero);
        W.Panel(p, 0, 0, 1000, 1800, W.Ink900);
        W.Panel(p, 0, 0, 1000, 100, W.Ink800);
        W.Label(p, "YouTube", 24, 15, 740, 70, 40, W.Chalk, TextAlignmentOptions.MidlineLeft);
        yt.statusText = W.Label(p, "", 24, 1700, 952, 90, 26, W.AmberSoft, TextAlignmentOptions.TopLeft);

        // search and the ten results
        RectTransform l = W.Group(p, "List View");
        yt.searchField = Search(l, ub, 20, 116, out yt.boxText);
        W.Btn(l, ub, "SearchEntered", "Search", 800, 116, 180, 80, true).fontSize = 30;
        W.Label(l, "A window opens: type after the <b>arrow</b>, then press Enter.", 22, 198, 956, 34, 24, W.ChalkDim, TextAlignmentOptions.MidlineLeft);
        yt.startHint = W.Label(l, "What are we watching?", 40, 760, 920, 100, 50, W.ChalkDim, TextAlignmentOptions.Center).gameObject;
        yt.cards = new GameObject[10]; yt.pictures = new RawImage[10]; yt.titles = new TextMeshProUGUI[10]; yt.infos = new TextMeshProUGUI[10]; yt.lengths = new TextMeshProUGUI[10];
        for (int i = 0; i < 10; i++)
        {
            TextMeshProUGUI t = W.Btn(l, ub, "Open" + i, "", 20, 242 + i * 135, 960, 129, false);
            RectTransform card = (RectTransform)t.transform.parent;
            yt.cards[i] = card.gameObject;
            yt.pictures[i] = Picture(card, 4, 4, 215, 121);
            yt.titles[i] = t;
            Place((RectTransform)t.transform, 236, 8, 712, 74);
            Style(t, 28, W.Chalk, TextAlignmentOptions.TopLeft, true);
            yt.infos[i] = W.Label(card, "", 236, 88, 712, 34, 23, W.ChalkDim, TextAlignmentOptions.TopLeft);
            Style(yt.infos[i], 23, W.ChalkDim, TextAlignmentOptions.TopLeft, false);
            W.Panel(card, 125, 93, 94, 32, new Color(0.02f, 0.03f, 0.04f, 0.88f));
            yt.lengths[i] = W.Label(card, "", 125, 93, 94, 32, 21, W.Chalk, TextAlignmentOptions.Center);
            card.gameObject.SetActive(false);
        }
        W.Btn(l, ub, "PrevPressed", "‹ Prev", 20, 1604, 220, 80, false);
        yt.pageText = W.Label(l, "", 260, 1604, 480, 80, 27, W.ChalkDim, TextAlignmentOptions.Center);
        yt.pageText.overflowMode = TextOverflowModes.Ellipsis;
        W.Btn(l, ub, "NextPressed", "Next ›", 760, 1604, 220, 80, false);

        // one video
        RectTransform d = W.Group(p, "Video View");
        W.Panel(d, 60, 130, 880, 495, W.Ink800);
        yt.videoPicture = Picture(d, 60, 130, 880, 495);
        yt.videoTitle = W.Label(d, "", 60, 650, 880, 150, 42, W.Chalk, TextAlignmentOptions.TopLeft);
        yt.videoTitle.overflowMode = TextOverflowModes.Ellipsis;
        yt.videoInfo = W.Label(d, "", 60, 812, 880, 90, 30, W.ChalkDim, TextAlignmentOptions.TopLeft);
        W.Btn(d, ub, "PlayPressed", "Play on the TV", 60, 925, 880, 140, true);
        W.Label(d, "Or paste this link into the TV", 60, 1100, 880, 50, 32, W.AmberSoft, TextAlignmentOptions.MidlineLeft);
        yt.linkField = LinkBox(d, 60, 1156);
        W.Label(d, "Click the box, press Ctrl+A then Ctrl+C, and paste it into the TV's URL bar.", 60, 1264, 880, 40, 24, W.ChalkDim, TextAlignmentOptions.MidlineLeft);
        W.Btn(d, ub, "BackPressed", "‹ Back to the list", 60, 1330, 880, 96, false);

        yt.listView = l.gameObject; yt.videoView = d.gameObject;
        d.gameObject.SetActive(false);
        W.SuperSampleUi(p);
        return root;
    }

    static void Place(RectTransform r, float x, float y, float w, float h) { r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); }

    static void Style(TextMeshProUGUI t, float size, Color c, TextAlignmentOptions a, bool wrap)
    {
        t.fontSize = size; t.color = c; t.alignment = a; t.enableWordWrapping = wrap; t.overflowMode = TextOverflowModes.Ellipsis;
    }

    static RawImage Picture(RectTransform parent, float x, float y, float w, float h)
    {
        var r = W.Rect(parent, "Picture", x, y, w, h).gameObject.AddComponent<RawImage>();
        r.raycastTarget = false;
        r.color = W.Ink800;
        return r;
    }

    static Text FieldText(RectTransform field, float w, float h, int size)
    {
        Text t = W.Rect(field, "Text", 18, 0, w - 36, h).gameObject.AddComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = size; t.color = W.Chalk; t.alignment = TextAnchor.MiddleLeft; t.supportRichText = false; t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }

    static VRCUrlInputField Search(RectTransform parent, UdonBehaviour ub, float x, float y, out TextMeshProUGUI over)
    {
        Image frame = W.Rect(parent, "Search Frame", x, y, 768, 80).gameObject.AddComponent<Image>();
        frame.color = W.AmberSoft; frame.raycastTarget = false;
        RectTransform f = W.Rect(parent, "Search Field", x + 3, y + 3, 762, 74);
        Image bg = f.gameObject.AddComponent<Image>(); bg.color = W.Ink950;
        Text t = FieldText(f, 762, 74, 22);
        t.color = new Color(0, 0, 0, 0); // it's a long address: the label over it says what matters
        var field = f.gameObject.AddComponent<VRCUrlInputField>();
        field.textComponent = t; field.targetGraphic = bg; field.lineType = VRCUrlInputField.LineType.SingleLine; field.navigation = new Navigation { mode = Navigation.Mode.None };
        UnityEventTools.AddStringPersistentListener(field.onEndEdit, new UnityAction<string>(ub.SendCustomEvent), "SearchEntered");
        over = W.Label(f, "Click here to search YouTube", 22, 0, 720, 74, 32, W.ChalkDim, TextAlignmentOptions.MidlineLeft);
        over.enableWordWrapping = false; over.overflowMode = TextOverflowModes.Ellipsis;
        return field;
    }

    static InputField LinkBox(RectTransform parent, float x, float y)
    {
        Image frame = W.Rect(parent, "Link Frame", x, y, 880, 100).gameObject.AddComponent<Image>();
        frame.color = W.Amber; frame.raycastTarget = false;
        RectTransform f = W.Rect(parent, "Link Field", x + 3, y + 3, 874, 94);
        Image bg = f.gameObject.AddComponent<Image>(); bg.color = W.Ink950;
        Text t = FieldText(f, 874, 94, 32);
        var field = f.gameObject.AddComponent<InputField>();
        field.textComponent = t; field.targetGraphic = bg; field.lineType = InputField.LineType.SingleLine; field.navigation = new Navigation { mode = Navigation.Mode.None };
        field.selectionColor = new Color(W.Amber.r, W.Amber.g, W.Amber.b, 0.45f); field.caretColor = W.AmberSoft; field.customCaretColor = true;
        return field;
    }
}
