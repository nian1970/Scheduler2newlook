# SecpwdService — Deployment & Configuration Guide
> SchedulerWeb — MiCC Password Encryption Service

---

## Overview

SecpwdService is a .NET Framework 4.8 Web API that wraps the legacy `secpwddecrypt.dll`.
It exposes a simple HTTP endpoint that SchedulerWeb (.NET 8) calls to encrypt passwords
for verification against the MiCC `nextccdb` database.

| Property | Value |
|---|---|
| Service URL | `http://localhost:5100/api/crypt` |
| Framework | .NET Framework 4.8 (x86) |
| Platform | IIS, 32-bit App Pool |
| DLL | `secpwddecrypt.dll` (XXTEA encryption) |

---

## Step 1 — Registry Key Configuration

The `secpwddecrypt.dll` checks a Mitel registry key to determine which encryption algorithm
to use. Without this key it falls back to the old legacy encryption which will **not** match
the passwords stored in `nextccdb` for MiCC 9.7+.

### Required Registry Key

| Property | Value |
|---|---|
| Path | `HKEY_LOCAL_MACHINE\SOFTWARE\Mitel\SeC\Common\Parameters` |
| Value Name | `Version` |
| Value Type | `REG_SZ (String)` |
| Value Data | `9.7.0.0` |

### Create via PowerShell (Run as Administrator)

Open PowerShell as Administrator and run:

```powershell
New-Item -Path "HKLM:\SOFTWARE\Mitel\SeC\Common\Parameters" -Force

New-ItemProperty -Path "HKLM:\SOFTWARE\Mitel\SeC\Common\Parameters" `
    -Name "Version" -Value "9.7.0.0" `
    -PropertyType String -Force
```

### Verify the Key Was Created

```powershell
Get-ItemProperty -Path "HKLM:\SOFTWARE\Mitel\SeC\Common\Parameters" -Name "Version"
```

Expected output:
```
Version : 9.7.0.0
```

> ⚠ This registry key must exist on the machine where SecpwdService runs in IIS.
> If SecpwdService is moved to a different server, the key must be recreated on that server.

### How the DLL Uses This Key

The DLL's `Crypt()` method calls an internal `isNew()` function that reads the registry key.
If the version is >= 9.7 it uses XXTEA encryption (new), otherwise it falls back to the old XOR cipher:

```
Registry key missing         →  OldCrypt()  →  e.g. 5<>B9
Version >= 9.6.1000 or 9.7+  →  NewCrypt()  →  e.g. Fmrjp6TV5rTDuh2I
```

---

## Step 2 — IIS Deployment

### Publish the Project

1. Right-click **SecpwdService** project in Visual Studio → **Publish**
2. Choose **Folder** → set path to `C:\inetpub\SecpwdService`
3. Click **Publish**

### IIS Application Pool Settings

| Setting | Value |
|---|---|
| .NET CLR Version | `v4.0` |
| Managed Pipeline Mode | `Integrated` |
| Enable 32-bit Applications | `True` ← critical for x86 DLL |
| Identity | `ApplicationPoolIdentity` or `LocalSystem` |

### IIS Site Settings

| Setting | Value |
|---|---|
| Site Name | `SecpwdService` |
| Physical Path | `C:\inetpub\SecpwdService` |
| Port | `5100` |
| Host Name | *(leave empty for localhost)* |

> ⚠ After any changes to the registry key, recycle the SecpwdService application pool
> in IIS Manager so the new key value is picked up.

---

## Step 3 — Testing the Service

After deploying to IIS and creating the registry key, verify the service is working
correctly using PowerShell before testing from SchedulerWeb.

### Test Encryption via PowerShell

Open PowerShell and run the following. Replace `99999` with the actual user password:

```powershell
$body = '{ "password": "99999", "encrypt": false }'
$response = Invoke-RestMethod -Uri "http://localhost:5100/api/crypt" `
    -Method Post -Body $body -ContentType "application/json"
$response
```

### Expected Results

| Condition | Result |
|---|---|
| Registry key present (v9.7+) | `result: Fmrjp6TV5rTDuh2I` (XXTEA, Base64) ✅ |
| Registry key missing | `result: 5<>B9` (old XOR cipher) ❌ |

> ⚠ If you get the old format (short string with special characters like `< > =`),
> the registry key is missing or the IIS app pool has not been recycled.

### Verify Against Database

Cross-check the encrypted result against `nextccdb` to confirm it matches what is stored:

```sql
SELECT logon_id, personal_id_num, tenant_id
FROM nextccdb.dbo.cc_user
WHERE logon_id = 'yourusername'
```

The `personal_id_num` column should match the encrypted result returned by the service.

---

## Troubleshooting

### Service returns old encryption format
- Registry key `HKLM:\SOFTWARE\Mitel\SeC\Common\Parameters` is missing
- Recreate the key and recycle the IIS application pool

### HTTP 500.21 error in IIS
- ASP.NET 4.x is not registered with IIS
- Run as Administrator:
  ```cmd
  %windir%\Microsoft.NET\Framework\v4.0.30319\aspnet_regiis.exe -i
  ```
- Or enable via Windows Features: IIS → Application Development Features → ASP.NET 4.8

### Login fails even with correct password
- Confirm registry key exists on the IIS server machine
- Confirm IIS App Pool has **Enable 32-bit Applications = True**
- Check that `tenant_id` in `cc_user` matches `TenantID` in `schedulerdb.Tenants`
- Verify user is not locked: `account_locked = 0` and `delete_date` is NULL or future

### SchedulerWeb cannot reach SecpwdService
- Confirm SecpwdService site is running in IIS on port 5100
- Check Windows Firewall allows localhost:5100
- Verify `CryptService.cs` points to `http://localhost:5100/api/crypt`

---

## Quick Reference Checklist

- [ ] Registry key created on IIS server machine
- [ ] SecpwdService published to `C:\inetpub\SecpwdService`
- [ ] IIS App Pool: .NET v4.0, Integrated, 32-bit enabled
- [ ] IIS Site bound to port 5100
- [ ] PowerShell test returns XXTEA Base64 result (e.g. `Fmrjp6TV5rTDuh2I`)
- [ ] Encrypted result matches `personal_id_num` in `nextccdb.cc_user`
- [ ] SchedulerWeb login tested successfully with MiCC user
