LANTERN PANELS 1.0.2 for VRChat worlds
======================================

Two in-world panels for ProTV:

  * Plex panel     Visitors connect THEIR OWN Plex, browse their library, and get a link to play in the TV.
  * YouTube panel  Anyone can search YouTube in the world and play a video on the TV. No app needed.


WHAT YOU NEED

  * A VRChat world project (Creator Companion or ALCOM) with the Worlds SDK 3.10 or newer.
  * ProTV 3 by ArchiTechVR. It's free and NOT included: add the repository
    https://vpm.techanon.dev/index.json in the Creator Companion or ALCOM, then add ProTV to your project.
    Made and tested with ProTV 3.0.0-beta.31.


SETTING UP

  1. Import LanternPanels.unitypackage (Assets > Import Package > Custom Package) and wait for Unity to finish.
  2. No TV in your scene yet? Choose  Lantern Panels > Add ProTV to this scene.
  3. Choose  Lantern Panels > Add Plex panel   and/or   Lantern Panels > Add YouTube panel.
     They appear beside the TV. Move them wherever suits your world.
     If a window about TextMeshPro opens, press "Import TMP Essentials" and choose the menu again.
  4. Upload your world as usual. There's nothing to host and no address to fill in.

  5. Want it to work in PUBLIC instances? VRChat blocks videos there unless you allow each site for your world.
     a. On vrchat.com open My Worlds > your world > Edit World Info.
     b. Under "Video Player Allowed Domains", add these one at a time, pressing + after each:
            api.u2b.cx      (YouTube panel: where the Play button starts)
            youtube.com     (YouTube panel: where it ends up. Needed as well!)
            plex.direct     (films from the Plex panel)
     c. Save, reload the page and check that all three are still listed.
     d. Close VRChat completely and open it again. A new instance alone may not pick up the change.
     Do this for every world you use the panels in: each has its own list. You don't need to upload again.
     Friends, invite and group-only instances don't need this.
     Plex addresses look like abc.plex.direct, and VRChat doesn't say whether plex.direct covers them. Try a film in a
     public instance; if the TV says "Access Denied", try adding *.plex.direct too.

     The TV says "(Access Denied) URL is not permitted"? Either a site above is missing from the list, or "Allow
     Untrusted URLs" is off on that device. If it plays in a friends-only instance, it's the list.

  Already have a panel from version 1.0.0? Delete it from the scene and add it again to get the new button.


WHAT VISITORS NEED

  * "Allow Untrusted URLs" switched on in VRChat's settings.
  * For the Plex panel, only the person sharing films needs:
      - the free Lantern app, open on the same PC as VRChat
      - their own Plex server, with Remote Access working
    Everyone else just watches.


USING THE PLEX PANEL

  Press Connect Plex, type the 6-digit code into the Lantern app, pick a film and press Copy link. Paste the link
  into the TV's URL bar. "Locked" at the top right means only the person who connected can use the panel; "Open to
  all" lets others browse and copy links too.

  No app yet? "Get the free app" under Connect Plex shows the download page's address to copy into a web browser.
  (VRChat worlds can't open a browser themselves.)

  A film's link works for about two days. It contains the address of the person's Plex server and a temporary
  Plex access key, and everyone in the instance receives it: only share films with people you trust.


USING THE YOUTUBE PANEL

  Click the search box, type after the arrow in the window that opens, press Enter, pick a video, press Play on the TV.
  ProTV's own lock decides who may change what's on.


QUEST AND PHONES

  The panels show and work for watching, and the YouTube panel can be used. Connecting Plex on the panel needs a PC, because the
  Lantern app has to run on the same machine as VRChat. Links copied on a PC play for everyone.
  Not tested on every device.


THINGS TO KNOW

  * YouTube searches go to api.u2b.cx, a free community service that isn't part of Lantern. If it's down, searching
    stops until it's back. What people type there is sent to that service.
  * VRChat allows a world one request every 5 seconds, so the Plex panel takes a few seconds to answer a press.
  * Share only films you have the right to show.


LICENCE

  MIT, see LICENSE.txt: use it in any world, change it, and pass it on, as long as the licence text stays with it.
  You don't have to credit Lantern inside your world.

  Lantern isn't made, endorsed or sponsored by Plex, YouTube, Google, VRChat or ArchiTechVR. Plex is a trademark of
  Plex, Inc. YouTube is a trademark of Google LLC. Other names belong to their owners.
