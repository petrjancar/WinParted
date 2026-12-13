# volume-maintenance Specification

## Purpose

Everyday care of a volume without leaving WinParted: checking it for errors and repairing it, optimizing it (trim or defragment, as Windows chooses for the drive) and opening it in File Explorer, using only what Windows supports and saying plainly what can't be stopped or undone.

## Requirements

### Requirement: Maintenance actions
For a selected partition the system SHALL offer, in a Maintenance group of the actions area, Check for errors, Optimize and Open in File Explorer, following the same availability, reason and protection rules as the other partition actions unless a requirement below says otherwise.

#### Scenario: Data volume selected
- **WHEN** the user selects the NTFS volume "Data (D:)"
- **THEN** the actions area shows a Maintenance group with Check for errors, Optimize and Open in File Explorer, all enabled

#### Scenario: Protected partition
- **WHEN** the user selects the EFI System partition
- **THEN** Check for errors and Optimize are disabled with the same reason the other actions give for system partitions

#### Scenario: Unformatted or unreadable partition
- **WHEN** the user selects a partition without a file system, or one Windows can't read
- **THEN** all three maintenance actions are disabled with the reason that the partition has no file system Windows can read

### Requirement: Check for errors
The system SHALL let the user check an NTFS, FAT32 or exFAT volume's file system for errors and SHALL report the result: no errors found, errors found and fixed, or errors found that still need a repair with the volume offline. For ReFS volumes the action SHALL be disabled with the reason that ReFS checks and repairs itself.

#### Scenario: NTFS check while in use
- **WHEN** the user starts Check for errors on the NTFS volume "Data (D:)"
- **THEN** the dialog explains that D: stays usable during the check and that Windows fixes the errors it can right away, and on confirmation Windows checks D:

#### Scenario: No errors
- **WHEN** a check on D: finds no errors
- **THEN** the user sees "No errors found on Data (D:)."

#### Scenario: NTFS errors fixed during the check
- **WHEN** a check on the NTFS volume D: finds errors and Windows fixes all of them while D: stays usable
- **THEN** the user sees that errors were found on Data (D:) and fixed

#### Scenario: NTFS errors that need a repair
- **WHEN** a check on the NTFS volume D: finds errors that Windows can only fix with D: offline
- **THEN** the user is told that Windows found errors on Data (D:) that need a repair, and is offered Repair now or Not now

#### Scenario: FAT32 or exFAT check
- **WHEN** the user starts Check for errors on the exFAT volume "STICK (E:)"
- **THEN** the dialog explains that Windows checks and fixes E: in one step, that E: is unavailable while it runs, and that programs using E: will lose access to it and may lose unsaved work; the check runs only after confirmation

#### Scenario: FAT32 or exFAT errors fixed
- **WHEN** a check on E: finds and fixes errors
- **THEN** the user sees that errors were found on STICK (E:) and fixed

#### Scenario: ReFS volume
- **WHEN** the user selects a ReFS volume
- **THEN** Check for errors is disabled with the reason that ReFS checks and repairs itself, so Windows offers no manual check

### Requirement: Repair after a check
When a check of an NTFS volume finds errors that need the volume offline, the system SHALL let the user repair them after a confirmation that warns the volume is unavailable during the repair and programs using it lose access. When Windows can't take the volume offline (the Windows volume or a volume holding the pagefile), the system SHALL instead schedule the repair for the next restart and say so.

#### Scenario: Repair a data volume
- **WHEN** the user chooses Repair now for D: and confirms
- **THEN** Windows repairs D:, which is unavailable while it runs, and the user sees that the errors on Data (D:) were fixed

#### Scenario: Repair the Windows volume
- **WHEN** a check of C: (the Windows volume) finds errors that need a repair and the user chooses Repair now
- **THEN** the dialog explains that Windows can't repair C: while it's running and will repair it the next time the computer restarts; on confirmation the repair is scheduled and the user is told to restart when convenient

### Requirement: Optimize
The system SHALL let the user optimize an NTFS or ReFS volume, letting Windows choose the right method for the drive, and the confirmation SHALL say which method that is: trim for SSDs and virtual disks, defragmentation for hard drives, and "the method that suits the drive" when the media type is unknown. Optimizing SHALL be available for the Windows volume. For FAT32 and exFAT volumes the action SHALL be disabled with the reason that Windows optimizes only NTFS and ReFS volumes here.

#### Scenario: Optimize an SSD volume
- **WHEN** the user chooses Optimize for C: on an NVMe SSD
- **THEN** the dialog says Windows will trim C:, which tells the SSD which blocks are no longer in use, that C: stays usable and that it usually takes under a minute; on confirmation Windows trims C:

#### Scenario: Optimize a hard drive volume
- **WHEN** the user chooses Optimize for D: on a hard drive
- **THEN** the dialog says Windows will defragment D:, that D: stays usable, and that it can take a long time and can't be stopped once it has started

#### Scenario: Optimize a volume on a virtual disk
- **WHEN** the user optimizes a volume on a virtual disk (VHD/VHDX)
- **THEN** the dialog says Windows will trim it, which can make the virtual disk file smaller

#### Scenario: FAT32 or exFAT volume
- **WHEN** the user selects a FAT32 or exFAT volume
- **THEN** Optimize is disabled with the reason that Windows optimizes only NTFS and ReFS volumes here

#### Scenario: Windows can't optimize the volume
- **WHEN** Windows reports that the volume can't be optimized
- **THEN** the user sees that Windows couldn't optimize this volume and that nothing was changed

### Requirement: Maintenance progress
While a check, repair or optimization runs, the system SHALL show which operation runs on which volume with an indeterminate progress indicator, because Windows' percentages restart with each pass, and SHALL NOT offer to stop it, because Windows can't stop it.

#### Scenario: Optimization running
- **WHEN** an optimization of D: is running
- **THEN** the user sees "Optimizing Data (D:)" with an indeterminate progress indicator and no Stop button

### Requirement: Open in File Explorer
The system SHALL let the user open a readable volume with a drive letter in File Explorer, without administrator rights, also while another operation is running. For a volume without a drive letter the action SHALL be disabled with a reason that suggests Change drive letter; for a locked BitLocker volume it SHALL be disabled with the BitLocker reason.

#### Scenario: Open a volume
- **WHEN** the user selects "Data (D:)" and chooses Open in File Explorer
- **THEN** File Explorer opens D:\ and runs without administrator rights

#### Scenario: Volume without a drive letter
- **WHEN** the selected volume has no drive letter
- **THEN** Open in File Explorer is disabled with the reason that the volume has no drive letter and that Change drive letter can give it one

#### Scenario: During another operation
- **WHEN** a format is running on Disk 1 and the user selects D: on Disk 0
- **THEN** Open in File Explorer is enabled while Check for errors and Optimize are disabled with the reason that another operation is in progress

#### Scenario: Read-only disk
- **WHEN** the volume is on a read-only disk
- **THEN** Open in File Explorer stays enabled
