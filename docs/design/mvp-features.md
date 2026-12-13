# WinParted MVP: Design Brief

This document is the input for the WinParted UI design. It describes **what** the MVP must show and do: every screen, state, dialog, and the exact wording of reasons, warnings and errors. It does not prescribe visual style beyond the platform constraints below. Visual design, layout details, iconography and motion are up to the designer.

Source of truth for behavior: `openspec/specs/`. If this brief and a spec disagree, the spec wins. Report the mismatch so the brief can be fixed.

---

## 1. Product summary

**WinParted** is a free, open-source (MIT) disk and partition manager for Windows 11, a modern, friendly take on GParted. It lets people see how their disks are divided and perform basic changes: create, delete, format and resize partitions, change drive letters and labels, and prepare or wipe whole disks.

### Who it's for

- **Primary:** a technically curious home user who must do one specific task: prepare a new SSD, wipe a USB stick, make room for a second partition, or understand why "Extend Volume" is greyed out. They aren't a storage expert and are nervous about losing data.
- **Secondary:** power users and IT people who know Disk Management and want a clearer, faster tool.

### Design principles

1. **Explain, don't just disable.** Every action the user can't take shows a short reason in plain language and, where possible, what to do instead. This is WinParted's main advantage over Windows Disk Management.
2. **Make data loss impossible to miss.** Destructive confirmations name the actual volume ("Photos (E:)", "120 GB used"), never "Partition 3". Clear disk requires typing the disk number.
3. **Show everything, protect what matters.** System partitions are always visible, but locked. Nothing is hidden.
4. **Immediate, honest operations.** There's no pending queue. Each action is validate, confirm, run, done. Long operations show progress and the app stays responsive.
5. **Calm by default.** Warnings only where they matter, so they still mean something.

---

## 2. Platform and constraints

| Topic | Constraint |
|---|---|
| UI framework | **WinUI 3** (Windows App SDK). Use **Fluent Design** and standard WinUI controls where possible (NavigationView or a custom list, InfoBar, ContentDialog, TeachingTip, ProgressBar/ProgressRing, NumberBox, ComboBox, Expander). Custom controls are fine where needed (the partition layout bar is custom). |
| OS | Windows 11 only. Use Windows 11 visuals freely: Mica backdrop, rounded corners, Windows 11 title bar and Fluent icons (Segoe Fluent Icons). |
| Themes | Light, Dark, and Windows High Contrast must all work. Follow the system theme. |
| Window | Resizable. Minimum **1000 x 640** effective pixels, which fits e.g. 1920 x 1080 at 150% scaling or 1366 x 768 at 100%. Smaller effective screens (such as 1280 x 720 at 150%) are not supported. |
| Rights | The app always runs as administrator (UAC prompt at launch). The title bar may show this subtly. |
| Language | English for MVP. Keep layouts tolerant of about 30% longer strings for future translation. |
| Units | Sizes use the same format as File Explorer: "512 GB" means 512 x 1024³ bytes, shown with three significant digits (e.g. "7.42 GB", "57.3 GB", "476 GB", "1.82 TB", "100 MB"). |
| Accessibility | Full keyboard operation (including selecting partitions in the layout bar), screen-reader names for every segment and action, never use color alone (combine with icon or text), and minimum contrast WCAG AA. |

---

## 3. Main window

### 3.1 Structure

The window has these regions (arrangement is up to the designer; the structure below is a suggestion):

```
+------------------------------------------------------------------+
| Title bar: WinParted                              [Refresh]      |
+-------------------+----------------------------------------------+
| DISK LIST         | SELECTED DISK                                |
|                   |  header: name, size, bus, style, status      |
|  Disk 0  (sys)    |  disk actions                                |
|  Disk 1           |                                              |
|  Disk 2  USB      |  PARTITION LAYOUT BAR                        |
|                   |  [EFI][MSR][====== C: ======][Rec][ free ]   |
|                   |                                              |
|                   |  DETAILS + ACTIONS for selected segment      |
|                   |  properties  |  actions (with reasons)       |
+-------------------+----------------------------------------------+
| (notifications: InfoBar / toast area)                            |
+------------------------------------------------------------------+
```

Selection model: one **disk** is selected in the list. In its layout bar, one **segment** (a partition or an unallocated region) may be selected. The details and actions area reflects the segment if one is selected, otherwise the disk.

### 3.2 Disk list

One entry per disk, showing:

- **Disk number** ("Disk 0") and **friendly name** ("Samsung SSD 980 PRO 1TB").
- **Total size**.
- **Bus type** as a short tag or icon: NVMe, SATA, USB, SD, Virtual (VHD/VHDX), Other. When Windows reports the media type, it follows the bus: "NVMe SSD", "SATA HDD" (added after the MVP, used by Optimize). When Windows doesn't report it (many USB sticks, virtual disks), only the bus is shown.
- **Partition style**: GPT, MBR or "Not initialized".
- A small **overview of the layout** (a mini partition bar) is recommended so users can tell disks apart at a glance.
- **Status indicators** (icon + text, see section 4): System disk, Offline, Read-only, Health warning, Managed by Windows (dynamic / Storage Spaces), Busy (operation running).

A **drive without media** (such as an empty card reader slot) shows no size and no layout overview: its line reads "USB · No media" and it carries a neutral **No media** indicator (section 4.2).

Disks are ordered by disk number.

### 3.3 Selected disk header

- Number, friendly name, size, bus type, partition style.
- Operational status (Online / Offline) and health status (Healthy / Warning / Unhealthy, with Windows' text).
- Laid out in rows: number and friendly name, then the status chips.
- No action buttons here (changed after the MVP): disk-level actions are in the actions area (section 3.6) when the disk itself is selected, reached from a partition through the "back to the disk" link (section 3.5). An offline disk keeps its centered **Bring online** button (section 4.2).

### 3.4 Partition layout bar (custom control)

The visual centerpiece. A horizontal bar for the selected disk:

- One segment per partition **and** per unallocated region larger than 1 MB, in on-disk order.
- Width proportional to size, with a **minimum width** so tiny partitions (e.g. 16 MB MSR on a 2 TB disk) are still visible and clickable. A small "not to scale" hint is fine.
- **Unallocated** segments must look clearly different from partitions (e.g. hatched or outlined).
- Each partition segment shows, space permitting:
  - Title: `Label (X:)`, or `X:` without label, or `Label` without letter, or a **type name**: "EFI System", "Microsoft Reserved", "Recovery", "Unformatted", "Unknown filesystem".
  - File system (NTFS, exFAT, FAT32, ReFS, or none).
  - Size.
  - **Used/free fill** for volumes Windows can read (e.g. a fill line or shaded portion at 60%).
  - **Lock badge** for protected segments (section 5).
- Selected segment has a clear selection state. Hover shows a tooltip with full info.
- Keyboard: Left/Right moves selection between segments; Enter/Applications key opens actions.
- If segment text doesn't fit, it collapses (title only, then icon only); full info is in the tooltip and details panel.

### 3.5 Details panel

Shows properties of the selected item.

**Back to the disk** (added after the MVP): with a partition or unallocated region selected, a breadcrumb line sits above the title: "Disk 1 › Data (D:)", where "Disk 1" is a link back to the disk's details and actions. The same happens when the user clicks the disk in the disk list (also the selected one) or presses Escape anywhere in the window (not while a dialog is open or in a text field). The disk's name in the header is plain text, not a link (an earlier clickable version was removed as confusing). The layout's screen-reader hint: "Partitions. Use the Left and Right arrow keys to move, Enter to go to actions, Escape to show the disk."

**Partition:**
- Title (as on the segment) and plain-language role description (e.g. "Windows needs this to start").
- Partition number, partition type (GPT type name or MBR type), offset ("starts at 1.2 GB"), size.
- File system, label, drive letter and other mount paths.
- Used space, free space, percentage used.
- Flags shown only when true: System, Boot, Hidden, Active (MBR), Read-only, Encrypted (BitLocker locked/unlocked).

**Unallocated region:**
- Size, offset, and a hint: "You can create a new partition here."

**Disk** (no segment selected):
- Everything in the header plus: unique ID / serial (shortened, copyable), sector size, location (e.g. "USB port"), number of partitions, total unallocated space.
- **Health details** (added after the MVP), right after the Health row. These are only the values Windows reports for the drive, with no verdict of WinParted's own: the Health row (Windows' status) stays the only judgement.
  - Temperature: "41 °C".
  - Estimated remaining life: "97%" (SSDs only; the same figure as in Windows Settings › Disks & volumes).
  - Powered on: "1,234 hours".
  - Uncorrected read errors and Uncorrected write errors: counts, e.g. "0" or "2".
  - A value the drive doesn't report has no row. NVMe drives usually report only temperature and remaining life.
  - When the drive reports nothing (USB sticks, card readers, virtual disks), one row instead: "Health details: Not reported by this drive".
  - The values are read when the disk is shown, which takes a moment. Until then the row reads "Health details: Reading…", and the rest of the panel is already there. They're read again on Refresh.
  - If Windows can't read them: "Health details: Couldn't be read". There's no notification, and nothing else is affected.
  - A drive without media (an empty card reader slot) shows no health details.
- Copy buttons confirm in place: the icon turns into a check mark with the tooltip "Copied" for two seconds (announced to screen readers). No notification.

### 3.6 Actions area

The actions available for the current selection, grouped logically. Disabled actions stay visible with their reason (section 7). How reasons are shown (inline text, info icon with TeachingTip, tooltip) is a design decision, but **the reason must be readable without hovering** for at least the most relevant disabled action (e.g. Extend on C:). Keyboard and screen-reader users must be able to reach it.

| Selection | Actions |
|---|---|
| Disk | Initialize, Bring online / Take offline, Clear disk |
| Partition | Format, Delete, Shrink, Extend, Change drive letter, Change label; **Maintenance** group (added after the MVP): Check for errors, Optimize, Open in File Explorer |
| Unallocated region | Create partition |

### 3.7 Refresh

A **Refresh** button (and F5) reloads all information. Selection is kept if the item still exists; if a selected partition is gone, the selection moves to its disk.

---

## 4. States the design must cover

### 4.1 App-level states

| State | Content |
|---|---|
| **Loading** (startup, refresh) | Skeleton or progress indicator in place of the disk list and layout; no empty flash. Refresh after startup should not blank the UI (show a subtle indicator instead). |
| **Load error** | "WinParted couldn't read disk information." + short explanation + **Try again** button. Technical details expandable. |
| **Missing administrator rights** | Full-window message: "WinParted needs administrator rights to manage disks." + **Restart as administrator** button. Shown only if the app somehow starts unelevated. |
| **Operation running** | See section 8. Browsing still works; all modifying actions disabled with reason "Another operation is in progress." |

### 4.2 Disk states

| State | How it looks / behaves |
|---|---|
| **Normal** | Layout bar with segments. |
| **System disk** | Badge "System disk". Initialize, Clear, Take offline disabled. Unprotected partitions and free space on it are still editable. |
| **Not initialized** | No layout; instead an empty-state panel: "This disk isn't set up yet." + **Initialize** as primary action. Clear disk stays visible but disabled ("This disk is already empty."). |
| **Offline** | Layout replaced with "This disk is offline. Its volumes aren't available in Windows." + Windows' offline reason if any (e.g. "Policy", "Signature collision") + **Bring online** as primary action. |
| **Read-only** | Badge "Read-only". Every modifying action disabled except **Turn off read-only** (section 6.12), listed first in the disk actions. Typical case: SD card with write-protect switch. If the disk is also **offline**, Bring online stays available too (it writes no data), and the offline panel shows **Turn off read-only** next to it; once online, the disk shows the normal read-only state. Turn off read-only is never shown on a writable disk. |
| **Health warning / unhealthy** | Warning badge + Windows' health text. Actions still allowed (subject to other rules), but the user should notice. |
| **Managed by Windows** (dynamic disk, Storage Spaces) | Lock badge + "Managed by Storage Spaces" / "Dynamic disk - managed by Disk Management". Everything read-only. |
| **Busy** | Operation running on this disk; progress shown (section 8). |
| **No media** (added after the MVP) | A drive with nothing in it, typically an empty slot of a card reader. Windows reports it as an offline 0-byte disk, but WinParted shows it as what it is. Disk list: "USB · No media", no size, no layout overview, a neutral **No media** badge. Header: only the bus and **No media** chips. Layout replaced with a card: "No media." + "Insert a card or disk to use this drive." (no button). Details: bus type, status "No media", serial number, location. Actions: Initialize and Clear disk are disabled with the no-media reason (section 7.1); Bring online, Take offline and Turn off read-only aren't listed. Inserting a card shows it within about 3 seconds under the same disk number, with no "connected" notification; removing it returns to No media. The letter Windows keeps for an empty slot is never offered in drive letter lists (sections 6.4, 6.9). |

### 4.3 Segment states

| State | Notes |
|---|---|
| Normal volume | Label/letter, FS, size, fill. |
| Protected (locked) | Lock badge + role description (section 5). |
| Unformatted (RAW) | "Unformatted"; Format and Delete available. |
| Unknown filesystem (e.g. Linux ext4) | "Unknown filesystem", no used/free; only Delete available. |
| BitLocker locked | Lock badge + "Locked by BitLocker". |
| BitLocker unlocked | Small "Encrypted" indicator; normal actions. |
| No drive letter | Title from label or type; details show "No drive letter". |
| Unallocated | Distinct look; "Unallocated" + size. |
| Selected / hover / focus | Clear, accessible states. |

### 4.4 Empty state

If no disks are found (unusual): "No disks found." + **Refresh**.

---

## 5. Protected items (lock model)

Protected items are **always visible**, carry a **lock badge** and a **one-line role description**, and the blocked actions show the reason. There is **no override** in the MVP: no "advanced mode" or "unlock" option anywhere.

| Item | Role description | Allowed actions |
|---|---|---|
| EFI System partition | "EFI System - Windows needs this to start" | none |
| Microsoft Reserved (MSR) | "Microsoft Reserved - used by Windows, contains no files" | none |
| Recovery partition | "Recovery - Windows uses this to repair itself" | none |
| Other boot/system partition (e.g. MBR "System Reserved") | "System partition - Windows needs this to start" | none |
| Windows volume (usually C:) | "Windows is installed here" | Shrink, Extend, Change label |
| Pagefile / crash dump volume | "Windows uses this volume for virtual memory" | Shrink, Extend, Change label |
| Locked BitLocker volume | "Locked by BitLocker" | none |
| Dynamic disk (whole) | "Dynamic disk - managed by Disk Management" | none |
| Storage Spaces member (whole) | "Managed by Storage Spaces" | none |
| System disk (disk level) | "System disk - Windows is installed on this disk" | disk-level: none; partition-level: per item |
| Read-only disk (whole) | "This disk is write-protected" | Turn off read-only (disk) |

---

## 6. Dialogs

All modifying operations use a dialog (ContentDialog or similar). Common rules:

- **Title** = action + target, e.g. "Format Data (D:)?", "Clear Disk 3?".
- Body states **what will change** and **what will be lost**, naming target by label, letter and disk number.
- **Primary button** names the action ("Format", "Delete", "Clear disk"), never "OK". Destructive primary buttons use a destructive style. **Cancel** is always available.
- **Keyboard, the same in every dialog:** Enter presses the highlighted (default) button, and Escape cancels. The primary button is the default while the input is valid, so Enter in a field confirms with the value as typed (the preview already shows it). While the primary button is disabled (invalid input, wrong disk number, minimum size still being calculated), no button is highlighted and Enter does nothing. Delete partition has nothing to type, so **Cancel is its default** and Enter cancels.
- Invalid input disables the primary button and shows the reason next to the field.
- If the target disk is disconnected or changes while the dialog is open, the dialog **closes itself** and a notification says: "This disk was disconnected or changed. Nothing was modified."
- Cancel never changes anything.

### 6.1 Initialize disk

- Target: uninitialized disk.
- Field: **Partition style**, a choice between:
  - **GPT (recommended)**: "Works with all modern PCs and disks larger than 2 TB." *(preselected)*
  - **MBR**: "Only needed for very old PCs or devices that don't support GPT. Limited to 2 TB and four partitions."
- Warning when MBR is chosen for a disk larger than 2 TB: "With MBR, only the first 2 TB of this 4 TB disk can be used."
- Primary: **Initialize**.
- Result: an MBR disk shows one unallocated region. A GPT disk shows a 16 MB **Microsoft Reserved** partition (Windows creates it automatically; locked) followed by one unallocated region.

### 6.2 Take offline / Bring online

- **Take offline** confirmation: "Take Disk 2 offline?" / "Its volumes (F:) won't be available in Windows until you bring the disk online again. No data is deleted." Primary: **Take offline** (non-destructive style).
- **Bring online** can run without a confirmation (non-destructive). A progress/success notification is enough.

### 6.3 Clear disk (strongest confirmation)

- Title: "Clear Disk 3?"
- Shows: **friendly name, size, bus type** (e.g. "SanDisk Ultra USB 3.0 - 57.3 GB - USB"), and a **labelled partition bar** of the disk with **used space per volume** (e.g. "BACKUP (E:) 41 GB used").
- Text: "All partitions and files on this disk will be erased. This cannot be undone."
- Input: "Type **3** to confirm:" with a short text box. The primary button stays disabled until the exact disk number is typed.
- Primary: **Clear disk** (destructive).
- After success: notification "Disk 3 was cleared." with action **Initialize now**, which opens the Initialize dialog for that disk. On USB sticks Windows keeps an empty MBR partition table, so the disk shows as empty MBR with only unallocated space; then the action is **Create partition** instead.

```
+-----------------------------------------------------------+
|  Clear Disk 3?                                            |
|                                                           |
|  SanDisk Ultra USB 3.0  -  57.3 GB  -  USB                |
|  [== BACKUP (E:) 41 GB used ==][ free ]                   |
|                                                           |
|  All partitions and files on this disk will be erased.    |
|  This cannot be undone.                                   |
|                                                           |
|  Type 3 to confirm:  [   ]                                |
|                                [Cancel]  [Clear disk]     |
+-----------------------------------------------------------+
```
*(Wireframe for content only; visual design is open.)*

### 6.4 Create partition

- Target: an unallocated region.
- Fields:
  - **Size**: number input + unit (MB / GB), default = the whole region. Range 1 MB to region size. Optionally a slider or visual preview showing the new partition at the start of the region and the remainder staying free.
  - **Format**: on by default; option **Don't format** (creates an empty partition with no file system and no drive letter).
  - **File system**: NTFS (default), exFAT, FAT32. Unavailable options are disabled with the reason (section 7.3). ReFS is not offered for formatting in the MVP (existing ReFS volumes are still shown and can be resized).
  - **Volume label**: empty by default; validated per file system (section 7.3).
  - **Drive letter**: first free letter by default; dropdown of free letters plus "No drive letter". A letter is free only if no drive holds it, including an empty card reader slot (which holds a letter without a partition). If the letter is taken by another drive before Create runs, the partition is still created and formatted, without a letter (section 8.1).
  - **Quick format**: on by default.
- When "Don't format" is selected, the file system, label, letter and quick format fields are disabled.
- MBR limit: if no more partitions fit, Create partition is disabled before the dialog (section 7).
- Primary: **Create**.

### 6.5 Delete partition

- Title: "Delete Photos (E:)?"
- Body: "All files on Photos (E:) on Disk 2 will be permanently erased (120 GB used). The space will become unallocated."
- Second line (volumes only): "Programs using Photos (E:) will lose access to it and may lose unsaved work. Close them first." Windows disconnects them instead of refusing, so this warning replaces any "volume in use" error.
- Unknown filesystem variant: "Windows can't read this partition (it may be used by Linux or another operating system). Its contents will be permanently erased."
- Unformatted variant: no used-space line.
- Primary: **Delete** (destructive).

### 6.6 Format volume

- Title: "Format Data (D:)?"
- Fields: **File system** (default: current, or NTFS), **Volume label** (default: current), **Allocation unit size** (default "Default (recommended)", then values Windows supports), **Quick format** (on).
- **Quick format** is available for every file system. One exception: on a virtual disk (VHD/VHDX) with NTFS selected, full format is disabled with the reason "Windows can't do a full NTFS format on a virtual disk. Quick format works."
- A full format reports real percentage progress (about 45 s per GB on a typical USB stick), so the progress bar is determinate; a quick format takes a few seconds.
- When quick format is off, explanation: "A full format checks the whole partition for errors. It can take a long time and can't be stopped once started."
- Body warning: "All files on Data (D:) will be erased (37 GB used)."
- Second line: "Programs using Data (D:) will lose access to it and may lose unsaved work. Close them first."
- File system choices: NTFS, exFAT, FAT32 (no ReFS in the MVP).
- Drive letter is kept.
- Primary: **Format** (destructive).

### 6.7 Shrink volume

- Only NTFS / ReFS.
- **Loading state:** Windows can take up to about half a minute to report the smallest possible size of a large volume (22 s measured on a 476 GB system volume). While it calculates, show "Calculating the smallest possible size…" with an indeterminate indicator; the size input and Shrink stay disabled, Cancel works.
- Then shows **current size**, **minimum size** and **new size** input (number + unit, plus optional slider). A preview of the result: the volume gets smaller and **unallocated space appears directly after it**.
- If minimum is notably larger than used space, explanation: "Windows can't move some system files (like the pagefile or hibernation file), so this volume can't be made smaller than 180 GB right now."
- Note: "Shrinking can take several minutes and can't be stopped once started."
- Primary: **Shrink** (non-destructive style; data is kept).

### 6.8 Extend volume

- Only NTFS / ReFS, only into **unallocated space directly after** the volume.
- Shows current size, available space after it, and **new size** (default: maximum).
- Primary: **Extend**.

### 6.9 Change drive letter

- Dropdown of free letters + "No drive letter". Letters held by any drive, including an empty card reader slot, aren't listed.
- If the new letter is taken by another drive before the change runs, nothing is changed and the volume keeps its letter (section 8.1).
- When removing a letter: "Programs and shortcuts that use E: may stop working. The files on the volume are not affected."
- When changing: "Programs and shortcuts that use E: may need to be updated."
- Primary: **Change** / **Remove letter**.

### 6.10 Change label

- Text field prefilled with the current label.
- Live validation: NTFS/ReFS max 32 characters; exFAT max 15 characters; FAT32 max 11 characters and no `* ? . , ; : / \ | + = < > [ ] "`. Messages: "FAT32 labels can be at most 11 characters." and "FAT32 labels can't contain * ? . , ; : / \ | + = < > [ ] or quotes."
- Primary: **Save**.

### 6.11 Close while an operation is running

- Title: "An operation is still running"
- Body: "Formatting Data (D:) is still in progress. Closing WinParted will not stop it. Windows will finish it in the background, but you won't see the result here."
- Buttons: **Keep WinParted open** (default), **Close anyway**.

### 6.12 Turn off read-only (added after the MVP)

- Shown only on a read-only disk, online or offline. Disabled on a dynamic or Storage Spaces disk with that disk's usual reason.
- Title: "Turn off read-only for Disk 4?"
- Identity line as in the other disk dialogs: "Disk 4 · Msft Virtual Disk · 64.0 GB".
- Body: "Windows and programs will be able to change this disk and its volumes again. The read-only flag may have been set on purpose, by Windows or another tool. No data is changed."
- Primary: **Turn off read-only** (non-destructive style; Enter confirms). **Cancel** leaves the disk read-only.
- Success notification: "Disk 4 is no longer read-only."
- Still read-only afterwards (lock switch, write-protected hardware, disk image attached read-only, Windows policy): the operation's error (section 8) with the message in 8.1. The disk keeps its Read-only badge.

### 6.13 Maintenance (added after the MVP)

Check for errors, Optimize and Open in File Explorer form a **Maintenance** group in the partition actions. None of them erases data, so their dialogs use the non-destructive style and Enter confirms. Windows can't stop any of these operations once they've started (spike), so there's no Stop button, and progress is indeterminate: Windows' own percentages restart with each pass.

**Check for errors** (NTFS, FAT32, exFAT; ReFS disabled, see 7.3)

- Title: "Check Data (D:) for errors?" Primary: **Check**.
- NTFS body: "Data (D:) stays usable while Windows checks it. Windows fixes the errors it can right away. On a large volume this can take a while."
- FAT32/exFAT body: "Windows checks STICK (E:) and fixes any errors in one step. STICK (E:) is unavailable while it runs, which can take a while on a large volume." Followed by the programs warning used by Format and Delete: "Programs using STICK (E:) will lose access to it and may lose unsaved work. Close them first."
- Progress: "Checking Data (D:)".
- Results (notification): "No errors found on Data (D:)." / "Errors were found on Data (D:) and fixed."
- Errors left that need the volume offline (NTFS): a dialog instead of the notification.
  - Title: "Windows found errors on Data (D:)"
  - Body: "Windows fixed what it could, but some errors can only be repaired while Data (D:) is offline. Nothing else has been changed."
  - Buttons: **Repair now** (primary) and **Not now**. Not now shows the notification "Windows found errors on Data (D:) that still need a repair. Use Check for errors again when you're ready to repair them."

**Repair** (only reached from "Windows found errors")

- Title: "Repair Data (D:)?" Primary: **Repair**.
- Body: "Data (D:) is unavailable while Windows repairs it. On a large volume this can take a while, and it can't be stopped once it has started." Plus the programs warning.
- Progress: "Repairing Data (D:)". Success: "Windows repaired Data (D:)."
- The Windows volume and a volume with the pagefile can't be taken offline, so they're repaired at the next restart:
  - Title: "Repair C: at the next restart?" Primary: **Repair at restart**.
  - Body: "Windows can't repair C: while it's running. It will repair C: the next time the computer restarts, before Windows starts. The restart takes longer than usual."
  - Progress: "Scheduling a repair of C:". Success: "Windows will repair C: the next time the computer restarts. Restart when it suits you."

**Optimize** (NTFS and ReFS; FAT32 and exFAT disabled, see 7.3)

- Title: "Optimize Data (D:)?" Primary: **Optimize**. Windows chooses the method. The body says which one, from the disk's media type:
  - SSD: "Windows will trim C:, which tells the SSD which blocks are no longer in use. C: stays usable, and it usually takes under a minute."
  - Hard drive: "Windows will defragment Data (D:). Data (D:) stays usable, but it can take a long time and can't be stopped once it has started."
  - Virtual disk: "Windows will trim Scratch, which can make the virtual disk file smaller. Scratch stays usable."
  - Unknown: "Windows will optimize BACKUP (E:) with the method that suits the drive. BACKUP (E:) stays usable, but on a hard drive it can take a long time and can't be stopped once it has started."
- Progress: "Optimizing Data (D:)". Success: "Data (D:) was optimized."

**Open in File Explorer**

- No dialog: opens the volume's drive letter in File Explorer, which runs without administrator rights.
- Stays available while another operation runs and on a read-only disk, because it changes nothing.

---

## 7. Disabled-action reasons (copy)

Wording can be polished, but each reason must name the **specific obstacle** and, where possible, **what to do**. `{…}` are placeholders.

### 7.1 Global

| Situation | Reason text |
|---|---|
| Another operation running | "Another operation is in progress. Wait for it to finish." |
| Disk is read-only | "This disk is read-only. Use Turn off read-only to make it writable; if it has a lock switch, unlock it first." |
| Dynamic disk | "This is a dynamic disk. WinParted can't change dynamic disks. Use Disk Management." |
| Storage Spaces | "Managed by Storage Spaces. Use Storage Spaces in Settings to change it." |
| Disk offline | "This disk is offline. Bring it online first." |
| No media (empty card reader slot; checked before every other disk rule) | "There's no card or disk in this drive. Insert one first." |

### 7.2 Protected items

| Situation | Reason text |
|---|---|
| EFI / system partition | "Windows needs this partition to start. Changing it could make your PC unbootable." |
| MSR | "Windows reserves this partition. It contains no files and must not be changed." |
| Recovery | "Windows uses this partition to repair itself." |
| Windows volume, delete/format/letter | "Windows is running from this volume." |
| Pagefile volume, delete/format/letter | "Windows uses this volume for virtual memory." |
| Locked BitLocker | "This volume is locked by BitLocker. Unlock it in File Explorer first." |
| System disk: Initialize/Clear/Offline | "Windows is installed on this disk." |
| Unknown protection state (could not be checked) | "WinParted couldn't confirm this item is safe to change, so it's protected." |

### 7.3 Operation-specific

| Situation | Reason text |
|---|---|
| Extend blocked by a following partition | "{Volume} can only grow into free space directly after it. The {Next partition} partition is in the way." *(e.g. "C: can only grow into free space directly after it. The Recovery partition is in the way.")* |
| Extend: free space only before the volume | "A volume can only grow into free space after it. Moving partitions isn't supported." |
| Extend: no free space on disk | "There's no unallocated space after {Volume}." |
| Shrink/Extend on non-NTFS/ReFS | "Only NTFS and ReFS volumes can be resized. This volume is {FS}." |
| Shrink: already at minimum | "This volume can't be made any smaller right now." |
| Resize on unformatted | "Format this partition before resizing it." |
| Initialize on initialized disk | "This disk is already set up. To start over, use Clear disk." |
| Clear on a disk that isn't initialized | "This disk is already empty." |
| Take offline on removable media (USB flash drive, SD card) | "Windows can't take removable media, like USB flash drives, offline." |
| Create: MBR limit | "MBR disks are limited to four primary partitions." |
| Any action except Delete on unknown filesystem (Format, Shrink, Extend, letter, label) | "Windows can't read this partition. You can only delete it." |
| Naming the volume in a reason | Use the drive letter alone when the volume has one ("D: can only grow…"), otherwise its title ("Archive can only grow…"). |
| Label/letter on unformatted | "Format this partition first." |
| FAT32 option on > 32 GB | "WinParted formats FAT32 up to 32 GB, like Windows does. Use exFAT for larger drives." |
| No free drive letters | "All drive letters are in use." |
| Check for errors on ReFS | "ReFS checks and repairs itself, so Windows offers no manual check." |
| Check for errors on another file system (e.g. UDF) | "Windows can't check {FS} volumes for errors." |
| Optimize on FAT32/exFAT | "Windows can optimize only NTFS and ReFS volumes here. This volume is {FS}." |
| Open in File Explorer without a drive letter | "This volume has no drive letter. Use Change drive letter to give it one." |

---

## 8. Running operations

- **Immediate:** after confirmation the operation starts at once. There is no queue.
- **One at a time:** while running, all modifying actions everywhere are disabled ("Another operation is in progress."). Browsing, selecting and viewing details keep working.
- **Progress:** show "{Action} {target}", e.g. "Formatting Data (D:)", "Shrinking C:", with a percentage when Windows reports one and an indeterminate indicator otherwise. Maintenance (section 6.13) is always indeterminate. The affected disk and segment show a busy state.
- **Success:** layout refreshes; short notification, e.g. "Data (D:) was formatted as NTFS."
- **Failure:** a notification or dialog with:
  1. what happened, in plain language
  2. **whether anything was changed**
  3. what the user can do
  4. an expandable **Technical details** section (error code, raw message, copy button)

### 8.1 Error message examples

| Case | Message |
|---|---|
| Disk is read-only (became so during the dialog) | "Disk 2 is write-protected. Nothing was changed." |
| Still read-only after Turn off read-only | "Disk 4 is still read-only. It's probably locked by its hardware or a Windows policy. If it has a lock switch (like SD cards), slide it to unlocked and reconnect the disk. Nothing was changed." |
| Access denied | "Windows denied access to this disk. Nothing was changed." |
| Not enough space / size not supported | "Windows couldn't resize the volume to that size. Nothing was changed. Try a smaller change." |
| Target changed before running | "This disk was disconnected or changed. Nothing was modified." |
| Disk removed during operation | "Disk 3 was disconnected while formatting. The volume may be incomplete. Format it again before using it." |
| Partition created, format failed | "The partition was created, but formatting failed. It's shown as Unformatted. You can try formatting it again." |
| Change drive letter: the new letter was taken in the meantime | "Drive letter X: is already in use by another drive. Nothing was changed. The volume is still E:." What you can do: "Choose another letter." |
| Create partition: the chosen letter was taken in the meantime | "The partition was created and formatted, but drive letter F: is already in use by another drive." Was anything changed: "Yes. The partition was created and formatted, without a drive letter." What you can do: "Use Change drive letter to give it a letter." |
| Optimize refused by Windows | "Windows couldn't optimize this volume. Nothing was changed." |
| Unknown error | "Something went wrong and Windows didn't say why. Check Technical details. The disk may have been partly changed. Refresh to see its current state." |

---

## 9. Device changes (hot-plug)

- Disks appearing or disappearing update the list automatically within about 3 seconds.
- Non-blocking notification: "USB disk connected: SanDisk Ultra (57.3 GB)" / "Disk 3 was disconnected".
- Each disk is announced once. A drive without media is announced without a size: "USB disk connected: Generic MassStorageClass (no media)".
- A card inserted into or removed from a connected reader updates that slot within about 3 seconds, with no notification. Windows sends no event for this, so WinParted checks removable drives and empty slots every 2 seconds, except while the window is minimized or an operation is running.
- If the **selected** disk disappears: the first remaining disk is selected (the main area is never left empty) and the notification explains: "Disk 3 was disconnected. Showing Disk 0 instead."
- If a **dialog's** disk disappears or changes: the dialog closes (section 6, common rules).
- Changes to **other** disks never disturb an open dialog or a running operation.

---

## 10. Sample data for mockups

**Disk 0**: Samsung SSD 980 PRO 1TB, 931 GB, NVMe, GPT, Healthy, **System disk**

| # | Segment | FS | Size | Used | Notes |
|---|---|---|---|---|---|
| 1 | EFI System | FAT32 | 100 MB | n/a | locked |
| 2 | Microsoft Reserved | none | 16 MB | n/a | locked |
| 3 | Windows (C:) | NTFS | 830 GB | 412 GB | Windows volume, pagefile |
| 4 | Recovery | NTFS | 750 MB | n/a | locked |
| n/a | Unallocated | n/a | 100 GB | n/a | |

*(This layout shows the "Extend C: blocked by Recovery" reason.)*

**Disk 1**: WDC WD20EZAZ, 1.82 TB, SATA, GPT, Healthy

| # | Segment | FS | Size | Used |
|---|---|---|---|---|
| 1 | Data (D:) | NTFS | 1.2 TB | 740 GB |
| 2 | Unknown filesystem | n/a | 300 GB | n/a |
| n/a | Unallocated | n/a | 320 GB | n/a |

**Disk 2**: SanDisk Ultra USB 3.0, 57.3 GB, USB, MBR, Healthy

| # | Segment | FS | Size | Used |
|---|---|---|---|---|
| 1 | BACKUP (E:) | exFAT | 57.3 GB | 41 GB |

**Disk 3**: Generic SD/MMC, 29.7 GB, SD, **Not initialized**

**Disk 4**: Msft Virtual Disk, 64 GB, Virtual, GPT, **Offline** (reason: Policy) and **Read-only**

**Disk 6** (added with Turn off read-only): Lexar SDXC Card, 59.4 GB, SD, MBR, **Read-only**, one volume PHOTOS (H:), exFAT, 23.8 GB used

**Disk 7** (added with empty card reader slots): Generic STORAGE DEVICE, USB, **No media** (an empty card reader slot). It holds I:, so I: is never offered as a free letter.

---

## 11. Out of scope for MVP (don't design)

- Check & repair (chkdsk), defragment/optimize. *(Added after the MVP, section 6.13.)*
- Moving or copying partitions; resizing from the left.
- A pending-operations queue / "Apply" step.
- Converting between MBR and GPT without data loss.
- Linux filesystems (beyond showing "Unknown filesystem" and allowing delete).
- Storage Spaces, dynamic disks, RAID, BitLocker management (beyond showing state).
- Settings, update checks, telemetry, onboarding tours.

An **About** entry (version, MIT license, GitHub link) is in scope but can be minimal.

Update checks and the extended About dialog came after the MVP: see [installer-and-updates.md](installer-and-updates.md). So did Turn off read-only (section 6.12) and the maintenance actions (section 6.13).

---

## 12. Deliverables requested from design

1. Main window in light and dark theme, using the sample data, with Disk 0 and Disk 1 selected variants.
2. The partition layout bar component with all segment states (section 4.3), including narrow and collapsed variants.
3. Disk states: not initialized, offline, read-only, managed by Windows, unhealthy.
4. App states: loading, load error, missing admin rights, empty.
5. Every dialog in section 6, including validation-error and disabled-option states.
6. How disabled-action reasons are presented (inline and on demand).
7. Running-operation state (determinate and indeterminate), success and error notifications (with Technical details expanded).
8. Hot-plug notifications.
9. A component and token summary that maps to WinUI 3 / Fluent controls and theme resources.
