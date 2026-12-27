# Client demo on a free host

A demo address the client can open, at no cost, on [MonsterASP.NET](https://www.monsterasp.net/ASP.NET-Freehosting/):
it runs .NET 10 and SQL Server on its free plan and asks for no card. The API serves the Angular app itself, so the demo
is one website and one database. For real daily use, follow [OPERATIONS.md](OPERATIONS.md) instead.

## What the free plan means (checked 2026-12-27)
| Limit | Effect on the demo |
|-------|--------------------|
| Stops after 30 minutes without visitors | The first page is slow to open. Open it yourself just before a meeting. |
| Background work stops with it | Alerts and the morning report email only run while someone is using the app. |
| 256 MB memory, 1 GB database, limited traffic | Enough for a few people. Over the memory limit the app restarts. |
| No automatic backups | Keep the real records in your own database. Never use the demo as the only copy. |
| Archived after 6 months without visitors | Not a concern while the demo is in use. |

## 1. Create the site (once)
1. Sign up at monsterasp.net and choose the Free plan.
2. In the control panel, create a website. Its address looks like `yourname.runasp.net`.
3. Under **Databases**, create an **MSSQL** database. Copy its connection string.

## 2. Settings (once)
Open the website, then **Scripting > Environment variables**, and add:

| Name | Value |
|------|-------|
| `ConnectionStrings__Default` | The connection string from step 1 |
| `Jwt__Key` | A new random text of 48 or more characters. Don't reuse the one on your computer. |
| `Database__MigrateOnStartup` | `true` |
| `Database__SeedOnStartup` | `true` |
| `Seed__AdminEmail` | Your sign-in email |
| `Seed__AdminPassword` | A strong password, used only here |

To make a random key, run this in PowerShell:
```powershell
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```
Leave the ZATCA and email settings out, so the demo sends no invoices and no emails.

## 3. Publish (each time you want to show new work)
1. Get the latest code: `git pull`.
2. From the repository root, build the web app into the API project:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\prepare-demo.ps1
   ```
3. First time only: in the control panel open **Deploy**, switch **WebDeploy** on and choose **Download publish profile**.
   In Visual Studio right-click **GasStation.Api**, choose **Publish**, then **Import profile** and pick that file.
   Under **Show all settings**, set **Target runtime** to `win-x64` and **Deployment mode** to framework-dependent.
4. Click **Publish**. The first start also creates the database tables, so allow it a minute.
5. If the site stops working after a publish, check that the environment variables are still there and restart the site.

The publish profile holds a password. Git ignores it; don't send it to anyone.

## 4. Turn on HTTPS (once, before you sign in)
Free sites start without HTTPS, and signing in without it sends the password unprotected. After the first publish, open a
support ticket in the control panel: "Please activate HTTPS for yourname.runasp.net". When `https://` works, switch on
**HTTPS Redirect** on the site's **HTTPS** page.

## 5. Data: start empty, or copy yours
**Start empty.** Nothing to do. Sign in with the admin email and password from step 2.

**Copy the database from your computer**, to show what you have already entered:
1. In SQL Server Management Studio, right-click `GasStation` > **Tasks** > **Back Up**, and save a `.bak` file.
2. In the control panel, open the database > **Backups** > **Upload BAK file**, then **Restore**.
3. Restart the site. Sign in with the email and password you use on your computer. Set `Seed__AdminEmail` to that same
   email, or a second admin is created.

The copy is separate: changes on the demo don't come back to your computer, and restoring again replaces the demo's data.
It contains real figures on a server in Germany, so get the client's agreement first, and give them a Manager
user instead of your admin sign-in.

## If the site shows an error
"HTTP Error 500.30" means the app could not start, nearly always because of a missing or wrong environment variable. The
app names the setting in its log: see the host's
[debug logging guide](https://help.monsterasp.net/troubleshooting/logs/aspnet-core-debug-logging).
