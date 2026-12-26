// Lantern YouTube panel, for ProTV. MIT licence, see LICENSE.txt. Anyone in the world can use it: no app, no connecting.
//
// A VRChat world can only load addresses it was built with, plus what people type into an address box. So it
// uses api.u2b.cx, a free public service made for this (https://gitea.moe/lamp/vrchat-youtube-search-api): a
// search answers with the videos and which of this world's 2000 spare addresses now lead to each of them.
// One more of those addresses is a picture with all the thumbnails.
using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Data;
using VRC.SDK3.Image;
using VRC.SDK3.StringLoading;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common.Interfaces;

[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class LanternYouTubeSearch : UdonSharpBehaviour
{
    [Tooltip("ProTV's TV Manager.")]
    public UdonBehaviour tv;

    [Header("Addresses (set by Lantern Panels > Add YouTube panel)")]
    public VRCUrl searchUrl; // people type after it
    public VRCUrl[] pool;    // the spare addresses

    [Header("Views")]
    public GameObject listView;
    public GameObject videoView;
    public GameObject startHint;

    [Header("Texts")]
    public TextMeshProUGUI statusText;
    public TextMeshProUGUI pageText;
    public VRC.SDK3.Components.VRCUrlInputField searchField;
    [Tooltip("Drawn over the search box, whose own text is a long address: a hint, or what was searched for.")]
    public TextMeshProUGUI boxText;

    [Header("The ten videos on a page")]
    public GameObject[] cards;
    public RawImage[] pictures;
    public TextMeshProUGUI[] titles;
    public TextMeshProUGUI[] infos;
    public TextMeshProUGUI[] lengths;

    [Header("One video")]
    public RawImage videoPicture;
    public TextMeshProUGUI videoTitle;
    public TextMeshProUGUI videoInfo;
    public InputField linkField;

    // What everyone sees. Whoever does something becomes the owner.
    [UdonSynced] private int searchId;                     // changes with every search
    [UdonSynced] private string query = "";
    [UdonSynced] private string[] loads = new string[0];   // answers for this search, up to 20 videos each
    [UdonSynced] private int page;                         // two pages to an answer
    [UdonSynced] private int open = -1;                    // the video being looked at, on this page
    private const int PerPage = 10, MaxLoads = 6;
    private const float Near = 9f; // thumbnails are only fetched by people close enough to see them

    private bool waiting;     // for an answer
    private bool wantMore;    // … that continues this search
    private int moreFor;      // the search it continues
    private string note = "";
    private DataList list;    // this answer's videos
    private int listSheet, listNext;
    private string listOf = "";

    private VRCImageDownloader pageLoader;
    private Texture pageSheet;
    private string pageKey = "", loadingKey = "", failedKey = "";
    private VRCImageDownloader loading;
    private float nextLook, nextLoad;
    private float askedAt;
    private string words = ""; // what was searched for

    private void Start() { Render(); }

    private void Update()
    {
        if (Time.time < nextLook) return;
        nextLook = Time.time + 0.5f;
        FillSearch();
        FetchPictures();
        if (waiting && Time.time - askedAt > 20f)
        {
            waiting = false;
            Say("No answer from the YouTube search. Try again.");
        }
    }

    // ------------------------------------------------------------ searching

    /// The box needs the search address in front of what people type. VRChat drops an address that's put in while
    /// the box is hidden or only just appearing, so this looks again and again instead of doing it once.
    private void FillSearch()
    {
        if (searchField == null || searchUrl == null || !searchField.gameObject.activeInHierarchy) return;
        VRCUrl u = searchField.GetUrl();
        if (u == null || u.Get() == "") searchField.SetUrl(searchUrl);
    }

    private void ResetSearch() { if (searchField != null && searchUrl != null) searchField.SetUrl(searchUrl); }

    /// The search box's Enter (On End Edit ▸ SendCustomEvent "SearchEntered"), and the Search button.
    public void SearchEntered()
    {
        VRCUrl u = searchField.GetUrl();
        string s = u == null ? "" : u.Get();
        if (s == "") { ResetSearch(); return; }
        string b = searchUrl.Get();
        int start = b.IndexOf("&input=") + 7;
        if (s.Length < start || s.Substring(0, start) != b.Substring(0, start))
        {
            ResetSearch();
            Say("Something went wrong in the search box. Click it again and type after the arrow, without deleting what's there.");
            return;
        }
        string typed = s.Substring(start);
        int arrow = typed.LastIndexOf("→");
        if (arrow >= 0) typed = typed.Substring(arrow + 1);
        typed = typed.Trim();
        if (typed == "") { if (s != b) ResetSearch(); if (!waiting) Say("Click the search box and type what you're looking for."); return; } // nothing typed (or cancelled)
        ResetSearch();
        if (typed.Contains("%")) { Say("VRChat can't send a % sign. Leave it out and try again."); return; }
        if (waiting) { Say("Still waiting for the last search…"); return; }
        waiting = true;
        wantMore = false;
        askedAt = Time.time;
        words = Clean(typed);
        Say("Searching for \"" + words + "\"…");
        VRCStringDownloader.LoadUrl(u, (IUdonEventReceiver)this);
    }

    public override void OnStringLoadSuccess(IVRCStringDownload result)
    {
        waiting = false;
        DataToken t;
        if (!VRCJson.TryDeserializeFromJson(result.Result, out t) || t.TokenType != TokenType.DataDictionary || !t.DataDictionary.ContainsKey("results"))
        {
            Say("The YouTube search didn't answer properly. Try again in a moment.");
            return;
        }
        string answer = Tidy(t.DataDictionary);
        if (answer == "") { Say(wantMore ? "That's everything." : "Nothing found."); return; }
        if (wantMore && (moreFor != searchId || loads.Length >= MaxLoads)) return; // someone searched for something else meanwhile
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        if (wantMore)
        {
            string[] more = new string[loads.Length + 1];
            for (int i = 0; i < loads.Length; i++) more[i] = loads[i];
            more[loads.Length] = answer;
            page = loads.Length * 2;
            loads = more;
        }
        else
        {
            searchId = Random.Range(1, 1000000000);
            query = words;
            loads = new string[1];
            loads[0] = answer;
            page = 0;
        }
        open = -1;
        note = "";
        RequestSerialization();
        Render();
    }

    public override void OnStringLoadError(IVRCStringDownload result)
    {
        waiting = false;
        Say(result.ErrorCode == 401 || result.Error.Contains("ntrusted")
            ? "To search, turn on \"Allow Untrusted URLs\" in VRChat's settings (Comfort & Safety)."
            : "Couldn't reach the YouTube search. Try again in a moment. (" + result.ErrorCode + " " + result.Error + ")");
        Debug.Log("[Lantern] YouTube search: " + result.ErrorCode + " " + result.Error);
    }

    /// Keeps only what the panel shows: everyone here gets a copy. "" when there are no videos.
    private string Tidy(DataDictionary a)
    {
        DataToken t;
        DataList from = a["results"].TokenType == TokenType.DataList ? a["results"].DataList : null;
        if (from == null) return "";
        DataList to = new DataList();
        for (int i = 0; i < from.Count; i++)
        {
            if (from[i].TokenType != TokenType.DataDictionary) continue;
            DataDictionary r = from[i].DataDictionary;
            if (!r.ContainsKey("vrcurl") || Str(r, "id") == "") continue;
            DataDictionary v = new DataDictionary();
            v["u"] = (int)Num(r, "vrcurl");
            v["id"] = Str(r, "id");
            v["t"] = Clean(Str(r, "title"));
            v["c"] = r.TryGetValue("channel", TokenType.DataDictionary, out t) ? Clean(Str(t.DataDictionary, "name")) : "";
            v["d"] = r.TryGetValue("live", TokenType.Boolean, out t) && t.Boolean ? "LIVE" : Str(r, "lengthText");
            string views = Str(r, "shortViewCountText"), age = Str(r, "uploaded");
            if (views != "" && !views.Contains(" ")) views += " views";
            v["i"] = views + (views != "" && age != "" ? " · " : "") + age;
            if (r.TryGetValue("thumbnail", TokenType.DataDictionary, out t))
            {
                v["x"] = (int)Num(t.DataDictionary, "x"); v["y"] = (int)Num(t.DataDictionary, "y");
                v["w"] = (int)Num(t.DataDictionary, "width"); v["h"] = (int)Num(t.DataDictionary, "height");
            }
            to.Add(v);
        }
        if (to.Count == 0) return "";
        DataDictionary o = new DataDictionary();
        o["r"] = to;
        o["sheet"] = a.ContainsKey("imagesheet_vrcurl") ? (int)Num(a, "imagesheet_vrcurl") : -1;
        o["next"] = a.ContainsKey("nextpage_vrcurl") ? (int)Num(a, "nextpage_vrcurl") : -1;
        return VRCJson.TrySerializeToJson(o, JsonExportType.Minify, out t) ? t.String : "";
    }

    /// Without what the font can't draw (emoji) and what it would take for formatting.
    private string Clean(string s)
    {
        s = s.Replace("<", "‹").Replace(">", "›");
        string o = "";
        int from = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if ((c < '\uD800' || c > '\uDFFF') && c != '\uFE0F' && c != '\u200D') continue;
            if (i > from) o += s.Substring(from, i - from);
            from = i + 1;
        }
        return (o + s.Substring(from)).Trim();
    }

    // ------------------------------------------------------------ buttons

    public void PrevPressed()
    {
        if (page <= 0) return;
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        // an answer with ten videos or fewer has no second page
        page--;
        Load(page / 2);
        if (page % 2 == 1 && list != null && list.Count <= PerPage) page--;
        Moved();
    }

    public void NextPressed()
    {
        if (loads.Length == 0 || waiting) return;
        Load(page / 2);
        int at = page / 2;
        if (page % 2 == 0 && list != null && list.Count > PerPage) at = -1;
        if (at < 0 || at + 1 < loads.Length)
        {
            Networking.SetOwner(Networking.LocalPlayer, gameObject);
            page = at < 0 ? page + 1 : (at + 1) * 2;
            Moved();
            return;
        }
        if (listNext < 0 || listNext >= pool.Length || loads.Length >= MaxLoads) { Say("That's everything. Search for something more exact?"); return; }
        waiting = true;
        wantMore = true;
        moreFor = searchId;
        askedAt = Time.time;
        Say("Getting more…");
        VRCStringDownloader.LoadUrl(pool[listNext], (IUdonEventReceiver)this);
    }

    public void BackPressed() { Look(-1); }
    public void Open0() { Look(0); }
    public void Open1() { Look(1); }
    public void Open2() { Look(2); }
    public void Open3() { Look(3); }
    public void Open4() { Look(4); }
    public void Open5() { Look(5); }
    public void Open6() { Look(6); }
    public void Open7() { Look(7); }
    public void Open8() { Look(8); }
    public void Open9() { Look(9); }

    private void Look(int i)
    {
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        open = i;
        Moved();
    }

    private void Moved()
    {
        note = "";
        RequestSerialization();
        Render();
    }

    public void PlayPressed()
    {
        DataDictionary v = Video(open);
        if (v == null || tv == null) return;
        int u = (int)Num(v, "u");
        if (u < 0 || u >= pool.Length) return;
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        RequestSerialization();
        tv.SetProgramVariable("IN_MAINURL", pool[u]);
        tv.SetProgramVariable("IN_ALTURL", VRCUrl.Empty);
        tv.SetProgramVariable("IN_TITLE", Str(v, "t"));
        tv.SendCustomEvent("_ChangeMedia");
        Say("Sent to the TV. If nothing happens, the TV may be locked.");
    }

    // ------------------------------------------------------------ showing it

    public override void OnDeserialization() { note = ""; Render(); }

    private void Say(string s)
    {
        note = s;
        if (statusText != null) statusText.text = s;
    }

    private void On(GameObject g, bool on) { if (g != null && g.activeSelf != on) g.SetActive(on); }

    /// Unpacks answer n, unless it's the one already unpacked.
    private void Load(int n)
    {
        string key = searchId + "/" + n;
        if (n < 0 || n >= loads.Length) { list = null; listOf = ""; listSheet = -1; listNext = -1; return; }
        if (key == listOf) return;
        listOf = key;
        list = null;
        DataToken t;
        if (!VRCJson.TryDeserializeFromJson(loads[n], out t) || t.TokenType != TokenType.DataDictionary) return;
        listSheet = (int)Num(t.DataDictionary, "sheet");
        listNext = (int)Num(t.DataDictionary, "next");
        DataToken r;
        if (t.DataDictionary.TryGetValue("r", TokenType.DataList, out r)) list = r.DataList;
    }

    private DataDictionary Video(int i)
    {
        int at = (page % 2) * PerPage + i;
        DataToken t;
        return i >= 0 && list != null && at < list.Count && list.TryGetValue(at, TokenType.DataDictionary, out t) ? t.DataDictionary : null;
    }

    private void Render()
    {
        if (loads == null) loads = new string[0];
        Load(page / 2);
        DataDictionary d = Video(open);
        bool showList = d == null;
        On(listView, showList);
        On(videoView, !showList);
        On(startHint, loads.Length == 0);
        if (boxText != null) boxText.text = query == "" ? "Click here to search YouTube" : "<color=#eef3f6>" + query + "</color>   <size=75%>click to search again</size>";
        if (pageText != null) pageText.text = loads.Length == 0 ? "" : "Page " + (page + 1);
        for (int i = 0; i < cards.Length; i++)
        {
            DataDictionary v = Video(i);
            On(cards[i], v != null);
            if (v == null) continue;
            titles[i].text = Str(v, "t");
            infos[i].text = Str(v, "c") + (Str(v, "i") == "" ? "" : "  ·  " + Str(v, "i"));
            lengths[i].text = Str(v, "d");
        }
        if (d != null)
        {
            videoTitle.text = Str(d, "t");
            videoInfo.text = Str(d, "c") + (Str(d, "d") == "" ? "" : "  ·  " + Str(d, "d")) + (Str(d, "i") == "" ? "" : "\n" + Str(d, "i"));
            if (linkField != null) linkField.text = "https://www.youtube.com/watch?v=" + Str(d, "id");
        }
        if (statusText != null) statusText.text = note;
        Pictures();
    }

    // ------------------------------------------------------------ thumbnails

    private void FetchPictures()
    {
        if (loading != null || Time.time < nextLoad) return;
        VRCPlayerApi me = Networking.LocalPlayer;
        string want = listSheet < 0 || list == null ? "" : searchId + ":" + listSheet;
        bool near = me != null && Vector3.Distance(me.GetPosition(), transform.position) < Near;
        if (want != "" && want != pageKey && want != failedKey && near) Fetch(want, listSheet);
    }

    private void Fetch(string key, int n)
    {
        if (n >= pool.Length) { failedKey = key; return; }
        loadingKey = key;
        loading = new VRCImageDownloader();
        TextureInfo how = new TextureInfo();
        how.GenerateMipMaps = true;
        how.WrapModeU = TextureWrapMode.Clamp;
        how.WrapModeV = TextureWrapMode.Clamp;
        loading.DownloadImage(pool[n], null, (IUdonEventReceiver)this, how);
    }

    public override void OnImageLoadSuccess(IVRCImageDownload result)
    {
        if (loading == null) return;
        if (pageLoader != null) pageLoader.Dispose();
        pageLoader = loading; pageSheet = result.Result; pageKey = loadingKey;
        loading = null;
        Pictures();
    }

    public override void OnImageLoadError(IVRCImageDownload result)
    {
        if (loading == null) return;
        failedKey = loadingKey;
        loading.Dispose();
        loading = null;
        nextLoad = Time.time + 5f;
    }

    private void Pictures()
    {
        bool here = pageSheet != null && pageKey == searchId + ":" + listSheet;
        for (int i = 0; i < pictures.Length; i++) Picture(pictures[i], Video(i), here);
        Picture(videoPicture, Video(open), here);
    }

    private void Picture(RawImage r, DataDictionary v, bool here)
    {
        here = here && v != null && v.ContainsKey("w");
        r.texture = here ? pageSheet : null;
        r.color = here ? Color.white : new Color(0.09f, 0.13f, 0.18f, 1f);
        if (here) r.uvRect = Area(pageSheet, (float)Num(v, "x"), (float)Num(v, "y"), (float)Num(v, "w"), (float)Num(v, "h"));
    }

    /// Where a thumbnail is in the big picture (the service counts from the top, Unity from the bottom).
    private Rect Area(Texture t, float x, float y, float w, float h)
    {
        return new Rect(x / t.width, 1f - (y + h) / t.height, w / t.width, h / t.height);
    }

    // ------------------------------------------------------------ helpers

    private string Str(DataDictionary d, string key)
    {
        DataToken t;
        return d != null && d.TryGetValue(key, TokenType.String, out t) ? t.String : "";
    }

    private double Num(DataDictionary d, string key)
    {
        DataToken t;
        if (d == null || !d.TryGetValue(key, out t)) return 0;
        if (t.TokenType == TokenType.Double) return t.Double;
        if (t.TokenType == TokenType.Int) return t.Int;
        return 0;
    }
}
