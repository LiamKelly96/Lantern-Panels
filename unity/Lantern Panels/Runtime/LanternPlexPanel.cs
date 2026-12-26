// Lantern Plex panel, for ProTV. MIT licence, see LICENSE.txt.
//
// One person connects their own Plex: their VRChat client talks to the Lantern app on the same PC (or to a
// pairing service, if the world was set up with one), and what they see is synced to everyone else.
// Films aren't played from here: the panel gives a link, and ProTV plays it for everyone.
//
// Lantern Panels > Add Plex panel builds and configures this. VRChat worlds can only use addresses baked in
// at upload, so there's one per button.

using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Components.Video;
using VRC.SDK3.Data;
using VRC.SDK3.StringLoading;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDK3.Video.Components.Base;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common.Interfaces;

[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class LanternPlexPanel : UdonSharpBehaviour
{
    // ------------------------------------------------------------ baked by the setup window
    [Header("Service addresses (set by Lantern Panels > Add Plex panel)")]
    public VRCUrl pairUrl;
    public VRCUrl viewUrl;
    public VRCUrl unpairUrl;
    public VRCUrl[] cmdUrls;   // 48, /w/cmd/0..47
    public VRCUrl[] playUrls;  // one per slot, /play/0..N-1
    public VRCUrl searchUrl;   // <service>/w/s/ : the search box starts with this; people type after it

    [Header("Optional: play through ProTV instead of the built-in player")]
    [Tooltip("ProTV's TVManager. When set, Lantern hands films to ProTV, which handles playback, sync and controls. Leave empty to use Lantern's own player.")]
    public UdonBehaviour proTV;

    [Header("Player (built-in mode)")]
    public BaseVRCVideoPlayer player;
    public AudioSource speaker;
    public Slider volumeSlider;

    [Header("Panel views")]
    public GameObject connectView;
    public GameObject codeView;
    public GameObject browseView;
    public GameObject detailView;

    [Header("Panel text")]
    public TextMeshProUGUI headerText;
    public TextMeshProUGUI statusText;
    public TextMeshProUGUI codeText;
    public TextMeshProUGUI pageText;
    public TextMeshProUGUI whereText;
    public TextMeshProUGUI detailTitle;
    public TextMeshProUGUI detailInfo;
    public TextMeshProUGUI controlStatus;
    public TextMeshProUGUI playPauseText;
    public TextMeshProUGUI[] libTexts;     // 8
    public GameObject[] libButtons;        // 8
    public TextMeshProUGUI[] itemTexts;    // 20
    public GameObject[] itemButtons;       // 20

    [Header("Lock and link")]
    [Tooltip("Label of the lock button: who can use the panel.")]
    public TextMeshProUGUI lockText;
    [Tooltip("Shows the film's link after Copy link, so anyone can select and copy it.")]
    public InputField linkField;
    [Tooltip("The search box (VRChat's URL box: typed text can only be sent as part of an address).")]
    public VRC.SDK3.Components.VRCUrlInputField searchField;
    public GameObject linkRow;

    [Header("Get the app")]
    [Tooltip("Where people can download the Lantern app. Worlds can't open a web browser, so the panel shows it to copy.")]
    public string appLink = "https://amnesiac.booth.pm/items/9488897";
    public InputField appLinkField;
    public GameObject appLinkRow;

    // ------------------------------------------------------------ synced (owner writes)

    [UdonSynced] private bool active;          // someone has a session
    [UdonSynced] private bool openToAll;       // the connected person lets everyone browse and get links
    [UdonSynced] private string viewJson = ""; // the last panel view
    [UdonSynced] private int videoSlot = -1;
    [UdonSynced] private int videoNonce;       // changes when a new video starts
    [UdonSynced] private string videoTitle = "";
    [UdonSynced] private double startServerTime; // server time at which video time was 0
    [UdonSynced] private bool paused;
    [UdonSynced] private float pausedAt;

    // ------------------------------------------------------------ local
    private const float RequestGap = 5.2f;    // VRChat allows one string load per 5 s
    private const float PollWaiting = 5.5f;   // while a code is shown
    private const float PollPaired = 15f;     // keeps the session alive and picks up changes
    private const float DriftLimit = 2f;

    private bool inFlight;
    private float nextRequestAt;
    private float lastPollAt;
    private int pendingCmd = -1;
    private bool pendingPair;
    private bool pendingUnpair;

    private int loadedNonce;
    private bool videoReady;
    private float nextDriftCheck;
    private string localNote = "";
    private string viewState = ""; // cached "state" of viewJson; parsing every frame is slow in Udon

    // ------------------------------------------------------------ lifecycle

    private VRCUrl pendingSearch; // a search waiting for its turn (requests are spaced out)

    private void Start()
    {
        ResetSearch();
        if (volumeSlider != null && speaker != null) volumeSlider.value = speaker.volume;
        Render();
    }

    /// True for the person whose Lantern app is connected.
    public bool IsMine() { return IsController() && viewState == "paired"; }

    /// True while anyone's Lantern app is connected.
    public bool IsConnected() { return active; }

    private bool IsController()
    {
        return active && Networking.IsOwner(gameObject);
    }

    private float nextFill;

    /// VRChat drops an address that's put in the search box while it's hidden or only just appearing: look again.
    private void FillSearch()
    {
        if (searchField == null || searchUrl == null || !searchField.gameObject.activeInHierarchy) return;
        VRCUrl u = searchField.GetUrl();
        if (u == null || u.Get() == "") ResetSearch();
    }

    private void Update()
    {
        if (Time.time >= nextFill) { nextFill = Time.time + 0.5f; FillSearch(); }
        if (Networking.IsOwner(gameObject) && (active || pendingPair || pendingUnpair)) Pump();

        if (proTV == null && videoReady && Time.time >= nextDriftCheck)
        {
            nextDriftCheck = Time.time + 2f;
            KeepInTime();
        }
    }

    // ------------------------------------------------------------ requests (controller only)

    /// One request at a time, spaced out: VRChat otherwise queues string loads and runs
    /// them in random order, which would scramble button presses.
    private void Pump()
    {
        if (inFlight || Time.time < nextRequestAt) return;

        VRCUrl url = null;
        if (pendingUnpair) { url = unpairUrl; pendingUnpair = false; }
        else if (pendingPair) { url = pairUrl; pendingPair = false; }
        else if (pendingSearch != null) { url = pendingSearch; pendingSearch = null; }
        else if (pendingCmd >= 0)
        {
            if (cmdUrls != null && pendingCmd < cmdUrls.Length) url = cmdUrls[pendingCmd];
            pendingCmd = -1;
        }
        else
        {
            float gap = viewState == "paired" || viewState == "offline" ? PollPaired : PollWaiting;
            if (Time.time - lastPollAt >= gap) { url = viewUrl; lastPollAt = Time.time; }
        }
        if (url == null) return;

        inFlight = true;
        nextRequestAt = Time.time + RequestGap;
        VRCStringDownloader.LoadUrl(url, (IUdonEventReceiver)this);
    }

    public override void OnStringLoadSuccess(IVRCStringDownload result)
    {
        inFlight = false;
        if (!Networking.IsOwner(gameObject)) return;
        string json = result.Result;
        DataToken token;
        if (!VRCJson.TryDeserializeFromJson(json, out token) || token.TokenType != TokenType.DataDictionary)
        {
            localNote = "The Lantern service sent something unexpected.";
            Render();
            return;
        }
        DataDictionary v = token.DataDictionary;
        string state = Str(v, "state");

        localNote = "";

        if (state == "none")
        {
            // Session gone (expired, or the app disconnected).
            if (active) EndSession("The Lantern app disconnected.");
            return;
        }
        if (state == "full" || state == "slow")
        {
            localNote = Str(v, "msg");
            if (state == "full") EndSession(localNote);
            else Render();
            return;
        }

        viewJson = json;
        viewState = state;
        active = true;
        ApplyNowPlaying(v);
        RequestSerialization();
        Render();
    }

    public override void OnStringLoadError(IVRCStringDownload result)
    {
        inFlight = false;
        if (!Networking.IsOwner(gameObject)) return;
        localNote = result.ErrorCode == 401 || result.Error.Contains("untrusted") || result.Error.Contains("Untrusted")
            ? "Turn on \"Allow Untrusted URLs\" in VRChat's settings, then press Connect again."
            : "Can't reach the Lantern app. Is it open on this PC? Retrying…";
        Render();
    }

    /// The controller saw the app start or stop a video.
    private void ApplyNowPlaying(DataDictionary v)
    {
        DataToken nowTok;
        bool hasNow = v.TryGetValue("now", out nowTok) && nowTok.TokenType == TokenType.DataDictionary;
        if (adoptNow)
        {
            adoptNow = false;
            videoNonce = hasNow ? (int)Num(nowTok.DataDictionary, "nonce", 0) : 0;
            return;
        }
        if (!hasNow)
        {
            if (videoNonce != 0)
            {
                videoNonce = 0;
                videoSlot = -1;
                videoTitle = "";
                if (proTV != null) ProTvStop();
                else StopLocal();
            }
            return;
        }
        DataDictionary now = nowTok.DataDictionary;
        int nonce = (int)Num(now, "nonce", 0);
        if (nonce == videoNonce || nonce == 0) return;
        videoNonce = nonce;
        videoSlot = (int)Num(now, "slot", -1);
        videoTitle = Str(now, "title");
        paused = false;
        pausedAt = 0f;
        startServerTime = 0; // set when the controller's video actually starts
        if (proTV != null) ProTvPlay();
        else LoadLocal();
    }

    // ------------------------------------------------------------ ProTV
    //
    // Driven through Udon variables and events (as ProTV documents for Udon Graph),
    // so this script compiles whether or not ProTV is in the project.

    private void ProTvPlay()
    {
        if (playUrls == null || videoSlot < 0 || videoSlot >= playUrls.Length) return;
        proTV.SetProgramVariable("IN_MAINURL", playUrls[videoSlot]);
        proTV.SetProgramVariable("IN_ALTURL", VRCUrl.Empty);
        proTV.SetProgramVariable("IN_TITLE", videoTitle);
        proTV.SendCustomEvent("_ChangeMedia");
    }

    private void ProTvStop()
    {
        proTV.SendCustomEvent("_Stop");
    }

    // Set when a session starts: the first update from the app only records what it says is playing,
    // so reconnecting (e.g. after rejoining the world) never restarts the film on the TV.
    private bool adoptNow;

    private void EndSession(string note)
    {
        active = false;
        openToAll = false; // each new session starts locked
        viewJson = "";
        viewState = "";
        videoNonce = 0;
        videoSlot = -1;
        videoTitle = "";
        pendingCmd = -1;
        localNote = note;
        // The film keeps playing. A link pasted into the TV doesn't depend on the Lantern session
        // (the Plex link works on its own for ~48 h), so leaving, reloading, disconnecting or the app
        // closing must not stop it for everyone. ProTV's own Stop button still stops it.
        if (proTV == null) StopLocal();
        RequestSerialization();
        Render();
    }

    // ------------------------------------------------------------ sync

    public override void OnDeserialization()
    {
        if (!Networking.IsOwner(gameObject) && localNote == "…") localNote = "";
        viewState = ViewState();
        if (proTV != null) { Render(); return; }
        if (videoNonce == 0)
        {
            if (loadedNonce != 0) StopLocal();
        }
        else if (videoNonce != loadedNonce)
        {
            LoadLocal();
        }
        else if (videoReady)
        {
            KeepInTime();
        }
        Render();
    }

    public override void OnOwnershipTransferred(VRCPlayerApi newOwner)
    {
        // The controller left: their Lantern session ends here, but whatever is on the TV keeps playing.
        if (Networking.IsOwner(gameObject) && active && !pendingPair) EndSession("The person controlling the panel left. The film keeps playing.");
        else Render();
    }

    public override void OnPlayerJoined(VRCPlayerApi p) { Render(); }

    // ------------------------------------------------------------ video

    private void LoadLocal()
    {
        loadedNonce = videoNonce;
        videoReady = false;
        if (player == null || playUrls == null || videoSlot < 0 || videoSlot >= playUrls.Length) return;
        player.Stop();
        player.LoadURL(playUrls[videoSlot]);
        localNote = "";
        Render();
    }

    public void RetryLoad()
    {
        if (videoNonce != 0 && !videoReady) LoadLocal();
    }

    private void StopLocal()
    {
        loadedNonce = 0;
        videoReady = false;
        if (player != null) player.Stop();
        Render();
    }

    public override void OnVideoReady()
    {
        videoReady = true;
        if (Networking.IsOwner(gameObject) && startServerTime == 0)
        {
            player.Play();
            return;
        }
        KeepInTime();
        if (!paused) player.Play();
    }

    public override void OnVideoStart()
    {
        if (Networking.IsOwner(gameObject) && active && startServerTime == 0)
        {
            startServerTime = Networking.GetServerTimeInSeconds() - player.GetTime();
            RequestSerialization();
        }
        Render();
    }

    public override void OnVideoEnd()
    {
        Render();
    }

    public override void OnVideoError(VideoError videoError)
    {
        videoReady = false;
        if (videoError == VideoError.RateLimited)
        {
            localNote = "Waiting a moment before loading the video…";
            SendCustomEventDelayedSeconds(nameof(RetryLoad), 5.5f);
        }
        else if (videoError == VideoError.AccessDenied)
        {
            localNote = "Turn on \"Allow Untrusted URLs\" in VRChat's settings to watch.";
        }
        else if (videoError == VideoError.InvalidURL)
        {
            localNote = "The video address didn't work. The Lantern app may have stopped.";
        }
        else
        {
            localNote = "This video can't be played here. Try the film's link again from the panel.";
        }
        Render();
    }

    private void KeepInTime()
    {
        if (player == null || !videoReady || startServerTime == 0) return;
        if (paused)
        {
            if (player.IsPlaying) player.Pause();
            if (Mathf.Abs(player.GetTime() - pausedAt) > DriftLimit) player.SetTime(pausedAt);
            return;
        }
        float target = (float)(Networking.GetServerTimeInSeconds() - startServerTime);
        float duration = player.GetDuration();
        if (duration > 0 && target > duration) return;
        if (Mathf.Abs(player.GetTime() - target) > DriftLimit) player.SetTime(target);
        if (!player.IsPlaying) player.Play();
    }

    // ------------------------------------------------------------ player controls (controller only)

    public void PlayPausePressed()
    {
        if (proTV != null || !CanControl() || !videoReady) return;
        if (paused)
        {
            startServerTime = Networking.GetServerTimeInSeconds() - pausedAt;
            paused = false;
        }
        else
        {
            pausedAt = player.GetTime();
            paused = true;
        }
        RequestSerialization();
        KeepInTime();
        Render();
    }

    public void BackTenPressed() { Seek(-10f); }
    public void ForwardTenPressed() { Seek(10f); }

    private void Seek(float delta)
    {
        if (proTV != null || !CanControl() || !videoReady || startServerTime == 0) return;
        if (paused) pausedAt = Mathf.Max(0f, pausedAt + delta);
        else startServerTime -= delta;
        RequestSerialization();
        KeepInTime();
    }

    public void VolumeChanged()
    {
        // Volume is per person, not synced.
        if (speaker != null && volumeSlider != null) speaker.volume = volumeSlider.value;
    }

    // ------------------------------------------------------------ panel buttons

    private bool CanControl()
    {
        if (IsController()) return true;
        localNote = active ? "The panel is locked. Only " + ControllerName() + " can use it." : "Press Connect Plex first.";
        Render();
        return false;
    }

    public void ConnectPressed()
    {
        if (active && !Networking.IsOwner(gameObject))
        {
            localNote = ControllerName() + " is already using this player.";
            Render();
            return;
        }
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        pendingPair = true;
        adoptNow = true;
        lastPollAt = Time.time;
        localNote = "Getting a code…";
        Render();
    }

    /// Shows or hides the app's download page address, just for the person who pressed it.
    public void GetAppPressed()
    {
        if (appLinkRow == null) return;
        appLinkRow.SetActive(!appLinkRow.activeSelf);
        if (appLinkField != null) appLinkField.text = appLink;
    }

    public void DisconnectPressed()
    {
        if (!IsController()) { CanControl(); return; }
        pendingUnpair = true;
        EndSession("Disconnected.");
    }

    private void Press(int k)
    {
        if (!IsController() && active && openToAll)
        {
            // Only the connected person's VRChat can reach their Lantern app, so hand the press to them.
            // A guest's Copy link (34) becomes "show link" (35): it can't reach the guest's clipboard.
            if (k == 34) k = 35;
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(GuestPress), k);
            localNote = "…";
            Render();
            return;
        }
        if (!CanControl()) return;
        pendingCmd = k; // the latest press wins if several are waiting
        localNote = "…";
        Render();
    }

    /// A guest pressed a panel button while the panel is open to everyone (runs on the controller).
    // ------------------------------------------------------------ search

    private void ResetSearch()
    {
        if (searchField != null && searchUrl != null) searchField.SetUrl(searchUrl);
    }

    /// True if u is the search address with something typed after it.
    private bool IsSearch(VRCUrl u)
    {
        if (u == null || searchUrl == null) return false;
        string s = u.Get();
        string b = searchUrl.Get();
        return b.Length > 0 && s.StartsWith(b) && s.Length > b.Length && s.Length <= b.Length + 300;
    }

    /// The search box's Enter (On End Edit ▸ SendCustomEvent "SearchEntered").
    public void SearchEntered()
    {
        if (searchField == null) return;
        VRCUrl u = searchField.GetUrl();
        ResetSearch();
        if (u == null || u.Get() == "" || (searchUrl != null && u.Get() == searchUrl.Get())) return;
        if (!IsSearch(u))
        {
            localNote = "Type what you're looking for after the last / in the search box.";
            Render();
            return;
        }
        if (IsController())
        {
            pendingSearch = u;
            localNote = "Searching…";
            Render();
            return;
        }
        if (active && openToAll)
        {
            SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(GuestSearch), u);
            localNote = "Searching…";
            Render();
            return;
        }
        CanControl(); // explains who can use the panel
    }

    /// A guest's search (the panel is open to all), run by the connected person.
    [NetworkCallable]
    public void GuestSearch(VRCUrl u)
    {
        if (!IsController() || !openToAll || !IsSearch(u)) return;
        pendingSearch = u;
    }

    [NetworkCallable]
    public void GuestPress(int k)
    {
        if (!IsController() || !openToAll) return;
        // Browsing (0–31) and showing a link (35) only: never stop, play or clipboard.
        if ((k < 0 || k > 31) && k != 35) return;
        pendingCmd = k;
    }

    /// Lock: the connected person chooses whether everyone can browse and get links.
    public void LockPressed()
    {
        if (!IsController())
        {
            localNote = active ? "Only " + ControllerName() + " can change this." : "Press Connect Plex first.";
            Render();
            return;
        }
        openToAll = !openToAll;
        localNote = openToAll ? "Open: anyone here can browse and get a film's link." : "Locked: only you can use the panel.";
        RequestSerialization();
        Render();
    }

    public void RefreshPressed() { Press(0); }
    public void PrevPagePressed() { Press(1); }
    public void NextPagePressed() { Press(2); }
    public void BackPressed() { Press(3); }
    public void PlaySelectedPressed() { Press(32); }
    public void StopPressed() { Press(33); }
    /// Puts the film's public link on the connected person's PC clipboard (via their Lantern app),
    /// to paste into the TV's URL bar. Works for everyone, with no public pairing service needed.
    public void CopyLinkPressed() { Press(34); }

    public void Lib0() { Press(4); }
    public void Lib1() { Press(5); }
    public void Lib2() { Press(6); }
    public void Lib3() { Press(7); }
    public void Lib4() { Press(8); }
    public void Lib5() { Press(9); }
    public void Lib6() { Press(10); }
    public void Lib7() { Press(11); }

    public void Item0() { Press(12); }
    public void Item1() { Press(13); }
    public void Item2() { Press(14); }
    public void Item3() { Press(15); }
    public void Item4() { Press(16); }
    public void Item5() { Press(17); }
    public void Item6() { Press(18); }
    public void Item7() { Press(19); }
    public void Item8() { Press(20); }
    public void Item9() { Press(21); }
    public void Item10() { Press(22); }
    public void Item11() { Press(23); }
    public void Item12() { Press(24); }
    public void Item13() { Press(25); }
    public void Item14() { Press(26); }
    public void Item15() { Press(27); }
    public void Item16() { Press(28); }
    public void Item17() { Press(29); }
    public void Item18() { Press(30); }
    public void Item19() { Press(31); }

    // ------------------------------------------------------------ rendering

    private string ViewState()
    {
        DataDictionary v = ParsedView();
        if (v == null) return "";
        return Str(v, "state");
    }

    private DataDictionary ParsedView()
    {
        if (string.IsNullOrEmpty(viewJson)) return null;
        DataToken t;
        if (VRCJson.TryDeserializeFromJson(viewJson, out t) && t.TokenType == TokenType.DataDictionary) return t.DataDictionary;
        return null;
    }

    private string ControllerName()
    {
        VRCPlayerApi o = Networking.GetOwner(gameObject);
        return Utilities.IsValid(o) ? o.displayName : "Someone";
    }

    private void Show(GameObject g, bool on)
    {
        if (g != null && g.activeSelf != on) g.SetActive(on);
    }

    private void SetText(TextMeshProUGUI t, string s)
    {
        if (t != null) t.text = s;
    }

    private void Render()
    {
        DataDictionary v = active ? ParsedView() : null;
        string state = v == null ? "" : Str(v, "state");
        bool waiting = state == "waiting";
        bool browsing = state == "paired" || state == "offline";
        DataToken detailTok;
        bool hasDetail = browsing && v.TryGetValue("detail", out detailTok) && detailTok.TokenType == TokenType.DataDictionary;

        Show(connectView, !waiting && !browsing);
        Show(codeView, waiting);
        Show(browseView, browsing && !hasDetail);
        Show(detailView, hasDetail);

        // Lock
        Show(lockText != null ? lockText.transform.parent.gameObject : null, browsing);
        SetText(lockText, openToAll ? "Open to all" : "Locked");

        // Header
        if (browsing) SetText(headerText, Str(v, "server") + "  <size=70%><color=#8d9caa>· " + ControllerName() + "</color></size>");
        else SetText(headerText, "Lantern · Plex");

        if (waiting)
        {
            SetText(codeText, Spaced(Str(v, "code")));
        }

        if (browsing)
        {
            RenderLibraries(v);
            RenderItems(v);
            int page = (int)Num(v, "page", 0);
            int pages = (int)Num(v, "pages", 0);
            SetText(pageText, pages > 0 ? "Page " + (page + 1) + " of " + pages : "");
            SetText(whereText, JoinList(v, "where", "  ›  "));
        }
        if (hasDetail) RenderDetail(v);

        // Status line: local problems first, then the service's message.
        string status = localNote;
        if (status == "" && v != null) status = Str(v, "msg");
        if (status == "" && state == "offline") status = "The Lantern app is offline. Reopen it on your PC.";
        if (status == "" && active && !Networking.IsOwner(gameObject))
            status = openToAll ? "Open to everyone: pick a film and press Copy link." : ControllerName() + " is choosing what to watch.";
        if (status == "" && proTV != null && videoNonce != 0) status = "Playing on the TV: " + videoTitle;
        SetText(statusText, status);

        // Player bar
        string ctrl = "";
        if (videoNonce != 0)
        {
            ctrl = videoTitle;
            if (!videoReady) ctrl = "Loading: " + videoTitle;
            else if (paused) ctrl = "Paused: " + videoTitle;
        }
        SetText(controlStatus, ctrl);
        SetText(playPauseText, paused ? "Play" : "Pause");
    }

    private void RenderLibraries(DataDictionary v)
    {
        DataToken libsTok;
        DataList libs = v.TryGetValue("libs", out libsTok) && libsTok.TokenType == TokenType.DataList ? libsTok.DataList : null;
        int current = (int)Num(v, "lib", 0);
        for (int i = 0; i < libButtons.Length; i++)
        {
            bool has = libs != null && i < libs.Count;
            Show(libButtons[i], has);
            if (!has) continue;
            DataToken name;
            libs.TryGetValue(i, out name);
            string label = name.TokenType == TokenType.String ? name.String : "";
            SetText(libTexts[i], i == current ? "<color=#ffcf8a><b>" + label + "</b></color>" : label);
        }
    }

    private void RenderItems(DataDictionary v)
    {
        DataToken itemsTok;
        DataList items = v.TryGetValue("items", out itemsTok) && itemsTok.TokenType == TokenType.DataList ? itemsTok.DataList : null;
        for (int i = 0; i < itemButtons.Length; i++)
        {
            bool has = items != null && i < items.Count;
            Show(itemButtons[i], has);
            if (!has) continue;
            DataToken it;
            items.TryGetValue(i, out it);
            if (it.TokenType != TokenType.DataDictionary) continue;
            DataDictionary d = it.DataDictionary;
            string kind = Str(d, "kind");
            string year = Num(d, "y", 0) > 0 ? " <color=#8d9caa>" + ((int)Num(d, "y", 0)) + "</color>" : "";
            string dot = kind == "show" || kind == "season" ? "<color=#b3c0ca>›</color> " : Dot((int)Num(d, "q", 2)) + " ";
            SetText(itemTexts[i], dot + Str(d, "t") + year);
        }
    }

    private void RenderDetail(DataDictionary v)
    {
        DataToken dt;
        v.TryGetValue("detail", out dt);
        DataDictionary d = dt.DataDictionary;
        int y = (int)Num(d, "y", 0);
        SetText(detailTitle, Str(d, "t") + (y > 0 ? " <color=#8d9caa>(" + y + ")</color>" : ""));
        int q = (int)Num(d, "q", 2);
        int dur = (int)Num(d, "dur", 0);
        string info = dur > 0 ? (dur / 3600) + "h " + ((dur / 60) % 60) + "m\n\n" : "";
        if (q == 1) info += Dot(1) + " Plays on Quest and PC.";
        else if (q == 0) info += Dot(0) + " Won't play on Quest: " + Str(d, "why") + ".\nPC viewers may still see it.";
        else info += Dot(2) + " Format unknown.";
        SetText(detailInfo, info);

        // The link box is always on the film page; Copy link fills it. It's a normal text box so
        // VRChat lets people click into it, select the link and copy it (anything typed is put back).
        string link = Str(d, "link");
        Show(linkRow, true);
        if (linkField != null && linkField.text != link) linkField.text = link;
    }

    // ------------------------------------------------------------ helpers

    private string Dot(int q)
    {
        if (q == 1) return "<color=#5fd3c4>●</color>";
        if (q == 0) return "<color=#f2707d>●</color>";
        return "<color=#f0a13a>●</color>";
    }

    private string Spaced(string code)
    {
        string s = "";
        for (int i = 0; i < code.Length; i++) s += (i > 0 ? " " : "") + code[i];
        return s;
    }

    private string Str(DataDictionary d, string key)
    {
        DataToken t;
        if (d != null && d.TryGetValue(key, out t) && t.TokenType == TokenType.String) return t.String;
        return "";
    }

    private double Num(DataDictionary d, string key, double fallback)
    {
        DataToken t;
        if (d == null || !d.TryGetValue(key, out t)) return fallback;
        if (t.TokenType == TokenType.Double) return t.Double;
        if (t.TokenType == TokenType.Int) return t.Int;
        if (t.TokenType == TokenType.Long) return t.Long;
        if (t.TokenType == TokenType.Float) return t.Float;
        return fallback;
    }

    private string JoinList(DataDictionary d, string key, string sep)
    {
        DataToken t;
        if (!d.TryGetValue(key, out t) || t.TokenType != TokenType.DataList) return "";
        DataList list = t.DataList;
        string s = "";
        for (int i = 0; i < list.Count; i++)
        {
            DataToken e;
            list.TryGetValue(i, out e);
            if (e.TokenType == TokenType.String) s += (s == "" ? "" : sep) + e.String;
        }
        return s;
    }
}
