# SecpwdService — Installation Guide

> Step-by-step guide to install SecpwdService on a Windows Server with IIS.

---

## Prerequisites

- Windows Server with IIS installed
- .NET Framework 4.8 installed
- IIS Management Console
- Administrator access
- The published `SecpwdService` folder (from Visual Studio Publish)
- `secpwddecrypt.dll` included in the published output

---

## Step 1 — Enable IIS Features

Open PowerShell as Administrator and run:

```powershell
Enable-WindowsOptionalFeature -Online -FeatureName IIS-WebServerRole -All
Enable-WindowsOptionalFeature -Online -FeatureName IIS-ASPNET45 -All
Enable-WindowsOptionalFeature -Online -FeatureName IIS-ISAPIExtensions -All
Enable-WindowsOptionalFeature -Online -FeatureName IIS-ISAPIFilter -All
```

Then verify ASP.NET 4.x is registered with IIS:

```cmd
%windir%\Microsoft.NET\Framework\v4.0.30319\aspnet_regiis.exe -i
```

---

## Step 2 — Publish from Visual Studio

1. Open the **SecpwdService** solution in Visual Studio
2. Right-click the **SecpwdService** project → **Publish**
3. Choose **Folder** as target
4. Set output path to a local folder, e.g. `C:\Publish\SecpwdService`
5. Click **Publish**

Verify the published folder contains:
```
C:\Publish\SecpwdService\
    ├── SecpwdService.dll
    ├── Web.config
    ├── bin\
    │    └── secpwddecrypt.dll   ← must be present
    └── ...
```

> ⚠ If `secpwddecrypt.dll` is missing from the `bin\` folder, copy it there manually
> before continuing.

---

## Step 3 — Copy Files to IIS Folder

Copy the published output to the IIS hosting folder:

```powershell
Copy-Item -Path "C:\Publish\SecpwdService\*" `
    -Destination "C:\inetpub\SecpwdService\" `
    -Recurse -Force
```

Or manually copy the folder to `C:\inetpub\SecpwdService\`.

---

## Step 4 — Create IIS Application Pool

1. Open **IIS Manager** (search `inetmgr` in Start)
2. In the left panel, expand the server → click **Application Pools**
3. In the right panel click **Add Application Pool...**
4. Configure as follows:

| Setting | Value |
|---|---|
| Name | `SecpwdServicePool` |
| .NET CLR Version | `.NET CLR Version v4.0` |
| Managed Pipeline Mode | `Integrated` |

5. Click **OK**
6. Right-click **SecpwdServicePool** → **Advanced Settings**
7. Find **Enable 32-Bit Applications** → set to **True** ← critical!
8. Click **OK**

---

## Step 5 — Create IIS Website

1. In IIS Manager, right-click **Sites** → **Add Website...**
2. Configure as follows:

| Setting | Value |
|---|---|
| Site name | `SecpwdService` |
| Application pool | `SecpwdServicePool` |
| Physical path | `C:\inetpub\SecpwdService` |
| Type | `http` |
| IP Address | `All Unassigned` |
| Port | `5100` |
| Host name | *(leave empty)* |

3. Click **OK**

---

## Step 6 — Set Folder Permissions

The IIS App Pool identity needs read access to the folder:

```powershell
icacls "C:\inetpub\SecpwdService" /grant "IIS AppPool\SecpwdServicePool:(OI)(CI)R" /T
```

---

## Step 7 — Create Registry Key

The `secpwddecrypt.dll` requires a Mitel registry key to use the correct
XXTEA encryption. Without it, the old encryption is used and logins will fail.

Run as **Administrator** in PowerShell:

```powershell
New-Item -Path "HKLM:\SOFTWARE\Mitel\SeC\Common\Parameters" -Force

New-ItemProperty -Path "HKLM:\SOFTWARE\Mitel\SeC\Common\Parameters" `
    -Name "Version" -Value "9.7.0.0" `
    -PropertyType String -Force
```

Verify it was created:

```powershell
Get-ItemProperty -Path "HKLM:\SOFTWARE\Mitel\\SeC\Common\Parameters" -Name "Version"
```

Expected output:
```
Version : 9.7.0.0
```

---

## Step 8 — Recycle App Pool and Start Site

In IIS Manager:

1. Click **Application Pools** → right-click **SecpwdServicePool** → **Recycle**
2. Click **Sites** → right-click **SecpwdService** → **Start**

Or via PowerShell:

```powershell
Import-Module WebAdministration
Restart-WebAppPool -Name "SecpwdServicePool"
Start-Website -Name "SecpwdService"
```

---

## Step 9 — Test the Service

Open PowerShell and run:

```powershell
$body = '{ "password": "99999", "encrypt": false }'
$response = Invoke-RestMethod -Uri "http://localhost:5100/api/crypt" `
    -Method Post -Body $body -ContentType "application/json"
$response
```

### Expected Result

```
result
------
Fmrjp6TV5rTDuh2I
```

| Result | Meaning |
|---|---|
| Base64 string e.g. `Fmrjp6TV5rTDuh2I` | ✅ Correct — XXTEA encryption working |
| Short string e.g. `5<>B9` | ❌ Registry key missing — repeat Step 7 |
| Connection refused | ❌ IIS site not running — check Step 8 |
| HTTP 500.21 | ❌ ASP.NET not registered — repeat Step 1 |

---

## Troubleshooting

### HTTP 500.21 — Handler error
ASP.NET 4.x is not registered with IIS. Run as Administrator:
```cmd
%windir%\Microsoft.NET\Framework\v4.0.30319\aspnet_regiis.exe -i
iisreset
```

### HTTP 500.0 — Internal Server Error
- Check that **Enable 32-bit Applications = True** on the App Pool
- Verify `secpwddecrypt.dll` exists in `C:\inetpub\SecpwdService\bin\`

### Connection Refused on port 5100
- Check the IIS site is started
- Check Windows Firewall is not blocking port 5100:
```powershell
New-NetFirewallRule -DisplayName "SecpwdService" -Direction Inbound `
    -Protocol TCP -LocalPort 5100 -Action Allow
```

### Wrong encryption output (old format)
- Registry key is missing — repeat Step 7
- Recycle the App Pool after adding the key

---

## Quick Reference Checklist

- [ ] IIS and ASP.NET 4.8 features enabled
- [ ] SecpwdService published from Visual Studio
- [ ] Files copied to `C:\inetpub\SecpwdService`
- [ ] `secpwddecrypt.dll` present in `bin\` folder
- [ ] App Pool created: .NET v4.0, Integrated, **32-bit = True**
- [ ] IIS Site created on port 5100
- [ ] Folder permissions set for App Pool identity
- [ ] Registry key `Version = 9.7.0.0` created
- [ ] App Pool recycled after registry key creation
- [ ] PowerShell test returns Base64 XXTEA result
