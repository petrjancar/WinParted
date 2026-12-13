## ADDED Requirements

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
