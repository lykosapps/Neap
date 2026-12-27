# Help support another headset

Neap is tested with the Stealth Pro II and Atlas Air. If you have a different
Turtle Beach headset that works with Swarm II, you can help Neap support it by
sending a short guided recording of what your headset reports. Neap talks to a
headset the way Swarm II does, so it can only support headsets that work with
Swarm II. It takes about five minutes, and you don't need to install anything
except Neap.

Recording only listens. It doesn't change anything on your headset.

## Before you start

- Get Neap from the
  [latest release](https://github.com/lykosapps/Neap/releases/latest) if
  you don't have it yet.
- Switch your headset on and connect it the way you normally do.
- On Linux, if Neap shows **Allow access**, choose it first. If Neap asks
  you to unplug the transmitter and plug it back in, do that before starting.
- On Windows, close Swarm II completely before stepping through controls.
  Neap warns you and offers a **Close Swarm II** button if it's still open.

## Record with guided capture

1. If your headset is plugged in and Neap can't write to it yet, choose
   **Help support this headset** in the banner at the top of Home. You can
   also open **Settings**, go to **Problems, feedback and other headsets**,
   and choose **Start guided capture** under **Help support another headset**.
2. Neap checks permissions, Swarm II and whether the headset answers. If the
   headset doesn't answer at all, choose **Capture details anyway** to save
   your USB hardware details and send those.
3. Follow each step on screen:
   - Turn the main volume wheel down and back up.
   - Turn the smaller wheel or balance dial down and back up.
   - Mute the microphone, then unmute it.
   - Press the Mode button once or twice.
   - Press any other buttons briefly (don't hold them down, as that can start
     Bluetooth pairing).
   - Switch the headset off, wait ten seconds, then switch it back on.
   Skip anything your headset doesn't have with **My headset doesn't have
   this**, or go back if you tapped too soon.
4. On Windows, the final step lets you compare settings that can only be
   changed in Swarm II (such as equaliser or microphone options). Pause Neap,
   change one setting in Swarm II, quit Swarm II completely, label what you
   changed, and choose **Read changes**. Repeat for as many settings as you
   like.
5. Choose **Finish and save**.

## Send it

1. Neap shows what it found on your headset, the name of the saved file, and
   a short privacy summary. Choose **Report on GitHub**.
2. Your browser opens a form with your Neap version, operating system,
   hardware details, findings, and any skipped steps filled in. When your
   headset reports a USB name, Neap fills that in too.
3. Your file manager opens with the recording (selected on Windows; in your
   Downloads folder on Linux, where Neap also offers **Copy file name**).
4. Sign in to GitHub if needed, check the headset name matches the box, and
   drag the recording into the **Recording** box, then submit it.

The file leaves out your headset's serial number, radio addresses, and your
PC and account names. Open it in a text editor if you'd like to check before
sending.

## Advanced: USB packet capture

The built-in Swarm II comparison covers most settings without extra tools. If
a setting only shows up as raw traffic Swarm II sends (or changes something
Neap can't read back yet), capturing USB packets on Windows is optional and
needs administrator rights and a restart.

1. Install [USBPcap](https://desowin.org/usbpcap/), then restart Windows.
2. Open **Windows PowerShell** as administrator and run:

   ```
   & "$env:ProgramFiles\USBPcap\USBPcapCMD.exe"
   ```

   It lists each USB connection (`\\.\USBPcap1`, `\\.\USBPcap2` and so on)
   and the devices on it. Find your transmitter or dock under its Turtle
   Beach name, note the connection's number and the device's own number
   beside its name, then close that window.
3. Quit Neap from its icon by the clock, and open Swarm II.
4. Download [capture.ps1](../tools/capture.ps1) and, in the same PowerShell
   window, run it with your two numbers, for example:

   ```
   .\capture.ps1 -Interface 2 -Device 1 -Seconds 600 -Name my-headset
   ```

   That records for ten minutes. If PowerShell refuses to run the script,
   run `Set-ExecutionPolicy -Scope Process Bypass` first.
5. While it records, change one setting at a time in Swarm II, wait about
   five seconds between changes, and write down the time and what you
   changed, for example `14:02:10 mic volume 50 to 70`.
