# disk-inventory Specification

## Purpose

Lets users see every disk attached to the computer, how each disk is divided into partitions and volumes, and how much space is used, in a form that is easy to understand.

## Requirements

### Requirement: Disk list
The system SHALL list every disk reported by Windows, showing for each its disk number, friendly name, total size, bus type (for example USB, NVMe, SATA, Virtual), media type (SSD or HDD, when Windows reports it), partition style (GPT, MBR or uninitialized), operational status and health status.

#### Scenario: Disks shown at startup
- **WHEN** the application starts on a computer with an internal NVMe disk and a USB stick
- **THEN** both disks are listed with number, name, size, bus type, partition style, status and health

#### Scenario: Uninitialized disk
- **WHEN** a disk has no partition table
- **THEN** it is listed with partition style "Not initialized"

#### Scenario: Unhealthy disk
- **WHEN** Windows reports a disk's health as Warning or Unhealthy
- **THEN** the disk is shown with a visible warning state and the reported health text

#### Scenario: Media type known
- **WHEN** Windows reports a disk as an SSD
- **THEN** the disk's details show "SSD" as its media type

#### Scenario: Media type unknown
- **WHEN** Windows doesn't report a disk's media type (for example some USB sticks and virtual disks)
- **THEN** no media type is shown for that disk, rather than a guess

### Requirement: Partition layout bar
For each disk the system SHALL show a horizontal bar with every partition and every unallocated region larger than 1 MB, in on-disk order, with each segment's width proportional to its size and a minimum visible width so small partitions remain selectable.

#### Scenario: Mixed layout
- **WHEN** a disk contains an EFI partition, an MSR partition, a data volume and 20 GB of unallocated space at the end
- **THEN** the bar shows four segments in that order, with the unallocated segment visually distinct from partitions

#### Scenario: Tiny partition
- **WHEN** a disk contains a 16 MB MSR partition on a 2 TB disk
- **THEN** the MSR segment is still visible and can be selected

### Requirement: Segment labelling
Each partition segment SHALL show its drive letter (if any), volume label (if any) or a plain-language type name (for example "EFI System", "Recovery", "Unknown filesystem"), file system and size; volume segments SHALL show used and free space.

#### Scenario: Data volume
- **WHEN** a partition holds an NTFS volume labelled "Data" with letter D: that is 60% full
- **THEN** its segment shows "Data (D:)", "NTFS", its size and a fill indicator for 60% used

#### Scenario: Unrecognized filesystem
- **WHEN** a partition contains a filesystem Windows cannot read (for example ext4)
- **THEN** its segment is labelled "Unknown filesystem" with its size and no used/free values

### Requirement: Details panel
The system SHALL show a details panel for the selected disk, partition or unallocated region containing all properties relevant to that item, including identifiers (disk number, partition number, GPT type or MBR type, offset), sizes, file system, label, access paths and status flags.

#### Scenario: Select a partition
- **WHEN** the user selects a partition in the layout bar
- **THEN** the details panel shows its partition number, type, offset, size, file system, label, drive letter or mount paths, and used/free space

#### Scenario: Select unallocated space
- **WHEN** the user selects an unallocated region
- **THEN** the details panel shows its offset and size and the actions available for it

### Requirement: Manual refresh
The system SHALL let the user reload all disk information on demand, and SHALL keep the current selection if the selected item still exists afterwards.

#### Scenario: Refresh keeps selection
- **WHEN** the user has partition 2 of Disk 1 selected and triggers refresh
- **THEN** the information is reloaded and partition 2 of Disk 1 remains selected

#### Scenario: Selected item gone after refresh
- **WHEN** the selected partition no longer exists after refresh
- **THEN** the selection moves to the containing disk

### Requirement: Loading and error states
The system SHALL show a loading state while disk information is being read and SHALL show a plain-language error with a retry action if disk information cannot be read.

#### Scenario: Storage service unavailable
- **WHEN** reading disk information fails
- **THEN** the user sees an explanation and a "Try again" action instead of an empty list

### Requirement: Back to the disk view
When a partition or unallocated region is selected, the system SHALL offer visible ways back to the disk's own details and actions: clicking the disk in the disk list (also when it is already selected) and a link with the disk's name at the top of the details panel. Pressing Escape anywhere in the main window SHALL do the same, unless a dialog is open or a text field has focus. The disk's name in the header is plain text, not a link.

#### Scenario: Click the selected disk
- **WHEN** partition 2 of Disk 1 is selected and the user clicks Disk 1 in the disk list
- **THEN** no segment is selected and the details panel and actions show Disk 1

#### Scenario: Click the disk name in the header
- **WHEN** partition 2 of Disk 1 is selected and the user points at or clicks "Disk 1" in the header
- **THEN** nothing happens: the name doesn't change on hover, shows no tooltip and keeps the partition selected

#### Scenario: Link in the details panel
- **WHEN** partition 2 of Disk 1 is selected
- **THEN** the top of the details panel shows "Disk 1 › Data (D:)", and clicking "Disk 1" shows the disk's details and actions

#### Scenario: Escape
- **WHEN** a segment is selected, no dialog is open, and the user presses Escape (with focus anywhere in the main window outside a text field)
- **THEN** the disk's details and actions are shown, and no tooltip with the key's name appears anywhere in the window

### Requirement: Drive without media
When Windows reports a disk as having no media (for example an empty slot of a card reader), the system SHALL show it as a drive without media instead of as an offline, uninitialized or 0-byte disk: a "No media" badge in place of its size, partition style, online and health status; a message to insert a card or disk in place of the layout; and only the details that apply without media.

#### Scenario: Empty card reader slot
- **WHEN** a USB card reader has a card in its microSD slot and nothing in its SD slot
- **THEN** the SD slot is listed with its number, name and bus type and a "No media" badge, without a size, partition style, Offline or health badge, and the card is listed as a normal disk

#### Scenario: Empty slot selected
- **WHEN** the user selects the empty slot
- **THEN** the main area says "No media. Insert a card or disk to use this drive." instead of the layout or the offline panel, and the details show bus type, status "No media", serial number and location, but no size, partition style, health or sector size

#### Scenario: Card inserted
- **WHEN** the user inserts a card into a slot shown as No media
- **THEN** within 3 seconds the slot shows the card's size, partitions and volumes like any other disk

#### Scenario: Card removed
- **WHEN** the user removes the card from a slot that stays connected
- **THEN** within 3 seconds the slot is shown as No media again, and if a partition on it was selected, the slot itself is selected

### Requirement: Disk health details
For a selected disk with media, the system SHALL show the health details Windows reports in the disk's details panel, next to the health status: temperature, estimated remaining life, powered-on time, and uncorrected read and write errors. It SHALL show only values the drive reports, never estimates, and SHALL NOT add a verdict of its own to Windows' health status.

#### Scenario: SSD with full counters
- **WHEN** the user selects an NVMe SSD that reports a temperature of 41 °C, 3% wear, 1,234 powered-on hours and no uncorrected errors
- **THEN** the details panel shows Temperature "41 °C", Estimated remaining life "97%", Powered on "1,234 hours" and Uncorrected read errors and Uncorrected write errors "0"

#### Scenario: Hard drive without wear
- **WHEN** the user selects a hard drive that reports temperature, powered-on hours and errors but no wear
- **THEN** those values are shown and there is no Estimated remaining life row

#### Scenario: Drive reports nothing
- **WHEN** the user selects a disk for which Windows reports no health details (for example a USB stick or a virtual disk)
- **THEN** the details panel shows "Not reported by this drive" in place of the health details

#### Scenario: Drive without media
- **WHEN** the selected drive has no media (an empty card reader slot)
- **THEN** no health details are shown or read

#### Scenario: Windows says the disk is healthy but it has uncorrected errors
- **WHEN** Windows reports the disk as Healthy and the drive reports 2 uncorrected read errors
- **THEN** the health status stays "Healthy" and the details show Uncorrected read errors "2", without a WinParted warning of its own

### Requirement: Reading health details
The system SHALL read a disk's health details when its details are shown and again when the user refreshes, without delaying the disk list, the layout or the rest of the details panel.

#### Scenario: Details still being read
- **WHEN** the user selects a disk and its health details haven't been read yet
- **THEN** the details panel shows the other disk properties at once and "Reading…" in place of the health details until they arrive

#### Scenario: Details can't be read
- **WHEN** Windows fails to return the health details for a disk
- **THEN** the details panel shows "Couldn't be read" in place of the health details, and the rest of the panel and the disk's actions keep working

#### Scenario: Refresh reads them again
- **WHEN** the user refreshes
- **THEN** the health details of the selected disk are read again and the new values are shown
