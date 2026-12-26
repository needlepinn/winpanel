# Shows the free space of the Windows drive, with a row for each drive.
# The panel runs this now and then, and adds "settings" when the last row is clicked.
param([string]$Action)

[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
if ($Action -eq 'settings') { Start-Process 'ms-settings:storagesense' }

$drives = @([IO.DriveInfo]::GetDrives() | Where-Object { $_.DriveType -eq 'Fixed' -and $_.IsReady })
$main = $drives | Where-Object { $_.Name -eq "$env:SystemDrive\" }

$items = @($drives | ForEach-Object {
    @{
        text = '{0} {1:N0} GB free of {2:N0} GB' -f $_.Name.TrimEnd('\'), ($_.AvailableFreeSpace / 1GB), ($_.TotalSize / 1GB)
        icon = [string][char]0xEDA2
        open = $_.Name
    }
})
$items += @{ text = 'Storage Settings'; icon = [string][char]0xE713; run = @('settings') }

@{
    text = '{0:N0} GB' -f ($main.AvailableFreeSpace / 1GB)
    icon = [string][char]0xEDA2
    tooltip = 'Free space on ' + $main.Name.TrimEnd('\')
    items = $items
} | ConvertTo-Json -Depth 4 -Compress
