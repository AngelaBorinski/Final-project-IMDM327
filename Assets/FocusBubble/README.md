# Focus Bubble: soundtrack onboarding, side menu and desk companion

## Setup
In Unity: **Focus Bubble > Set Up Soundtrack UI (rebuild)**, then save the scene (Ctrl+S).
It replaces any older Soundtrack System in the scene and includes the desk companion.
To add only the companion to an existing setup: **Focus Bubble > Add Desk Companions to Existing Menu**.
If the plushy models look pink: **Focus Bubble > Fix Plushy Materials** (the setup runs it too).

## What the user sees
1. **Onboarding** (in front of them): soundtrack cards, a volume slider and **Start focusing**.
2. **The room**: the side menu from Figma, about 45° to their right. It never moves on its own.
   Menu button opens the tabs; **Audio** unrolls the soundtrack carousel and volume slider; Audio again rolls it up.
   The carousel opens on the soundtrack that's playing. **Pointing at a card plays its soundtrack** as a preview;
   **clicking the card** makes it the background soundtrack. Look away or close the menu without clicking and
   the chosen soundtrack comes back. Onboarding works the same way: pointing at any card previews it.
3. **Desk companion**: **Companion** unrolls a carousel of 11 cards (no companion + 10 plushies). Pointing at a
   card puts that plushy on the desk as a preview; clicking it makes it their companion (remembered next time).
   The companion sits a little to the right, within view, facing the user. It goes on a scanned table when the
   scene has MR Utility Kit and a room scan; otherwise at a typical seated desk height (Desk Below Eyes).

4. **Focus space**: after onboarding, a light teal ring appears around the user at desk height. Point at it and
   press **A / X** (it brightens), push the thumbstick **up / down** to move it out / in, then **A / X** again to set
   it. A soft panel fades in along the ring and blocks out the room beyond the desk space. The app's own UI
   (menu, companion, pointer) always draws in front of the panel. Setup: **Focus Bubble > Add Desk Boundary**.

## Controls (several ways to do each thing)
| Action | Quest controllers | Editor, no headset |
|---|---|---|
| Click a card, arrow, tab, menu button or Start | Point + **A / X**, or point + press and release **grip / trigger** | Click |
| Browse onboarding cards | Either thumbstick left / right | Arrow keys or A / D |
| Volume | Point at the knob + **A / X**, thumbstick left / right, **A / X** again to stop; or point + hold **grip / trigger**, thumbstick, release | Point at the knob + **E**, arrow keys, **E** again; or hold left mouse on the knob + arrow keys |
| Move the desk companion | Point at it + hold **grip / trigger**, thumbstick: left / right slides it, up / down pushes it away / pulls it closer | Hold left mouse on it + arrow keys / WASD |
| Move the side menu | Point at it + hold **grip / trigger** (it lights up), thumbstick: left / right orbits, up / down raises / lowers; release to drop | Hold left mouse on the menu + arrow keys / WASD |

Whatever you point at gets a faint blue outline; it turns bright while it's active.

## Settings
- **Onboarding** (SoundtrackCarousel): **Show Every Launch** on = onboarding at every start (for testing and demos);
  off = only the first time. **Focus Bubble > Forget Saved Choices** resets soundtrack, volume, onboarding and companion.
- **Focus Menu** (FocusMenu): size, distance, starting angle, height, move speeds.
- **Soundtrack System** (SoundtrackManager): the soundtrack list. Add a card image and clip to add a soundtrack;
  the onboarding row and the menu carousel both pick it up.

- **Desk Companion** (CompanionManager): the companion list (card + plushy prefab), plushy height, where it
  sits (forward, right, desk height), and Model Yaw if a model doesn't face you.

## For scripts
```csharp
SoundtrackManager.Instance.Play(2);            // switch to option 2 and remember it
SoundtrackManager.Instance.SetVolume(0.4f);     // 0..1, remembered
CompanionManager.Instance.Choose(1);            // the bear (0 = no companion), remembered
```

## Audio notes
Tracks play as 2D audio with Force To Mono off, which binaural beats need. They're OGG instead of MP3
so loops don't have a gap.
