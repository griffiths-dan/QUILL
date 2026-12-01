# Quill printing-computer setup: configures the USB/RJ45 Ethernet adapter for the
# SlideMate AS's private link, verifies the connection, and lists the installed
# Windows printers so the right queue can be picked in Quill's Settings.
#
# Run via setup-printer-computer.bat (double-click), or from an ADMIN PowerShell:
#   powershell -ExecutionPolicy Bypass -File setup-printer-computer.ps1
param(
    [string]$PrinterIp = "192.168.1.7",
    [string]$LocalIp   = "192.168.1.10",
    [int]$DataPort     = 9100
)

try {
    Write-Host ""
    Write-Host "=== Quill / SlideMate AS printing-computer setup ===" -ForegroundColor Cyan
    Write-Host ""

    # Elevation check — no auto-relaunch (it hid errors); instruct instead.
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
        ).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) {
        Write-Host "This window is NOT running as administrator." -ForegroundColor Yellow
        Write-Host "Close it, then: Start menu > type 'powershell' > right-click"
        Write-Host "'Windows PowerShell' > Run as administrator, and run:"
        Write-Host ""
        Write-Host "  powershell -ExecutionPolicy Bypass -File `"$($MyInvocation.MyCommand.Path)`"" -ForegroundColor White
        Write-Host ""
        Read-Host "Press Enter to close"
        exit 1
    }

    # 1. Pick the wired adapter with a live cable that is NOT on the campus network.
    $candidates = @(Get-NetAdapter -Physical | Where-Object {
        $_.Status -eq 'Up' -and $_.Name -notmatch 'Wi-?Fi' -and $_.InterfaceDescription -notmatch 'Wireless|802\.11'
    })
    $adapter = $null
    foreach ($a in $candidates) {
        $ips = @(Get-NetIPAddress -InterfaceIndex $a.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue)
        $onCampus = @($ips | Where-Object {
            $_.IPAddress -like '10.*' -or $_.IPAddress -like '141.21*' -or
            $_.IPAddress -like '35.*' -or $_.IPAddress -like '67.194.*'
        })
        if ($onCampus.Count -eq 0) { $adapter = $a; break }
    }
    if ($null -eq $adapter) {
        Write-Host "No spare wired adapter with a live link was found." -ForegroundColor Yellow
        Write-Host "Check that the RJ45/USB adapter is plugged in, the printer's cable is"
        Write-Host "connected to it, and the printer is powered on. Adapters seen:"
        Get-NetAdapter | Format-Table Name, InterfaceDescription, Status -AutoSize | Out-Host
        Read-Host "Press Enter to close"
        exit 1
    }
    Write-Host ("Using adapter: {0}  ({1}, link {2})" -f $adapter.Name, $adapter.InterfaceDescription, $adapter.LinkSpeed)

    # 2. Static address on the printer's subnet; no gateway, so campus traffic is untouched.
    $have = @(Get-NetIPAddress -InterfaceIndex $adapter.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue |
        Where-Object { $_.IPAddress -eq $LocalIp })
    if ($have.Count -gt 0) {
        Write-Host "Static IP $LocalIp already set."
    } else {
        Get-NetIPAddress -InterfaceIndex $adapter.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue |
            Where-Object { $_.PrefixOrigin -eq 'Manual' } |
            ForEach-Object {
                Remove-NetIPAddress -InterfaceIndex $adapter.ifIndex -IPAddress $_.IPAddress -Confirm:$false -ErrorAction SilentlyContinue
            }
        New-NetIPAddress -InterfaceIndex $adapter.ifIndex -IPAddress $LocalIp -PrefixLength 24 -ErrorAction Stop | Out-Null
        Write-Host "Static IP set: $LocalIp/24"
    }

    # 3. Verify the printer answers.
    Write-Host ""
    Write-Host "Pinging the SlideMate at $PrinterIp ..."
    if (Test-Connection -ComputerName $PrinterIp -Count 2 -Quiet) {
        Write-Host "Ping OK." -ForegroundColor Green
    } else {
        Write-Host "No ping reply. Check the cable and that the printer is on, then run this again." -ForegroundColor Yellow
        Read-Host "Press Enter to close"
        exit 1
    }
    $tcp = Test-NetConnection -ComputerName $PrinterIp -Port $DataPort -WarningAction SilentlyContinue
    if ($tcp.TcpTestSucceeded) {
        Write-Host "Data port $DataPort open." -ForegroundColor Green
    } else {
        Write-Host "Port $DataPort not answering - check the printer's Network Settings (Data Port)." -ForegroundColor Yellow
    }

    # 4. Show installed printers so the right queue can be picked in Quill.
    Write-Host ""
    Write-Host "Installed Windows printers:"
    Get-Printer | Sort-Object Name | Format-Table Name, DriverName, PortName -AutoSize | Out-Host
    $likely = @(Get-Printer | Where-Object {
        $_.Name -match 'slide|pyramid|pismart|PMR' -or $_.DriverName -match 'slide|pyramid|pismart'
    })
    if ($likely.Count -gt 0) {
        Write-Host "Likely SlideMate queue (pick this name in Quill > Settings > Windows Printer):" -ForegroundColor Green
        $likely | Format-Table Name, DriverName, PortName -AutoSize | Out-Host
    } else {
        Write-Host "No obviously-matching queue name - check the list above; the right queue's" -ForegroundColor Yellow
        Write-Host "port should point at ${PrinterIp}:$DataPort." -ForegroundColor Yellow
    }

    Write-Host ""
    Write-Host "Done. In Quill: Settings > pick the printer > Print Output = SlideMate printer > Save > Print Test Slide." -ForegroundColor Cyan
}
catch {
    Write-Host ""
    Write-Host "SETUP FAILED:" -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    Write-Host $_.ScriptStackTrace
}
Read-Host "Press Enter to close"
