# COTI addon: WTT - CAG

Adds COTI support for the night vision goggles from **WTT - CAG**.

| File | Goggle | What COTI does |
|---|---|---|
| `com.wtt.cag_dtnvs.json` | ACTinBlack DTNVS (White Phos. and Green Phos.) | A COTI clips on to each tube |
| `com.wtt.cag_psq42.json` | L3Harris PSQ-42 | Thermal built in, both tubes |
| `com.wtt.cag_fpano.json` | L3Harris F-PANO | Thermal built in, all four tubes |
| `com.wtt.cag_skeetir.json` | PVS-14 SkeetIR | Thermal built in, its one tube |

## Installing

Copy the `.json` files into your server's COTI device folder:

```
<SPT>/user/mods/LennoxP90-COTI/nvghostcompat/
```

Loose, no subfolder.

⚠️ The path differs slightly between SPT versions: `SPT/user/mods/...` on 4.0 and
`SPT_Runtime/user/mods/...` on 4.1.

Every file here is prefixed `com.wtt.cag_`, so it is obvious which mod it belongs to, and uninstalling
means deleting the files carrying that prefix.

Restart the server.

## One COTI per tube

With COTI 3.3.0 or later each goggle gains a COTI slot per tube, and every COTI mounts on its own tube with the pose
in the file and draws its own circle. The inspect window shows the slots left to right, as the tubes sit:

| Goggle | COTI slots |
|---|---|
| ACTinBlack DTNVS | ECOTI L, ECOTI R |

ECOTI R is the slot COTI has always used, so a COTI already fitted stays where it is. The circles are measured from
BorkelRNVG's tube masks and assume Borkel's default mask size.

An older COTI reads the same files as one COTI in its usual slot, on the tube COTI has always used.

## Goggles with the thermal built in

The PSQ-42, the F-PANO and the PVS-14 SkeetIR have a thermal channel as part of the goggle, so they take no COTI:
they have no COTI slot, and you do not need to own or fit one. Put the goggles on, switch them on, and COTI's heat
shows in every tube. COTI's goggle power key (Ctrl+N unless you changed it) switches the heat off and on, and the
mode key changes the picture, the same as with a clip-on.

These three need a COTI newer than 3.5.2. An older COTI does not know them and treats them as ordinary goggles.

If you fitted a COTI to one of these goggles before installing this version of the addon, take it off first. The
slot is gone after the server restarts, and the game drops whatever was left in it.

## If you do not have WTT - CAG

Nothing breaks and you can leave the files in place. Every device here declares
`requires: com.wtt.cag`, so COTI skips it with one line in the log
rather than warning about items it cannot find.

## If you already played without this addon

An older COTI may have auto-discovered those goggles and written itself a stub with a guessed pose,
so they worked but sat wrong. Installing this takes precedence automatically - a measured pose always beats
a discovered guess - and the log names the superseded stub so you can delete it.

## Before going back to an older COTI

Take the extra COTI off the ECOTI L slot first. COTI before 3.3.0, and the older copy of this addon, give each goggle only its usual slot, and the game silently drops a COTI left in a slot that no longer exists.

## Why this is separate from COTI

COTI ships poses for the **vanilla** goggles only. These depend on another mod's items, so they
ship separately: a stock install carries no devices it can never use, and a wrong pose here can be
corrected without waiting for a COTI release.

## Retuning a pose

On SPT 4.1, fix a pose in the mount editor in the server's web UI: open SIC and pick **ECOTI -> Mount editor**
(`/coti/model`). Pick the goggle, click a tube's COTI and pose it in the inspector, using **Mirror from partner** as a
start for the opposite tube. **Save and push** rewrites this file in place. From COTI 3.3.0 the mount editor is the
only editor: the **COTI Pose** button on the inspect window is gone, and stays only in the 2.x line for SPT 4.0.

The circles come from the goggle type and have nothing to tune. `ADDONS.md` in the COTI source has the full field
reference.
