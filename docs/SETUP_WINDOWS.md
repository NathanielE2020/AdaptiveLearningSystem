# Windows Setup Guide

This guide recreates AdaptiveLearningSystem on another Windows computer. The application never creates a database, calls `Database.Migrate()`, or runs an EF migration.

## Required software

Install:

1. .NET 8 SDK.
2. Python 3.11 or Python 3.12 (64-bit). Select **Add Python to PATH** during installation.
3. SQL Server or SQL Server Express/LocalDB containing the existing project database.
4. Git or another method of copying the project source.

Visual Studio 2022 is optional. If used, install the **ASP.NET and web development** workload.

## Copy the project

Copy or clone the source without these generated directories:

- `bin/`
- `obj/`
- `.vs/`
- `Logs/`
- `App_Data/DataProtectionKeys/`
- `python_ai_service/.venv/`
- `python_ai_service/generated_videos/`
- `python_ai_service/logs/`

Those directories are recreated on the destination computer.

## One-command dependency setup

Open PowerShell in the project root:

```powershell
setup.cmd
```

The `.cmd` launcher applies a PowerShell execution-policy bypass only to the setup process; it does not change the computer's permanent policy.

The script:

- Confirms the .NET 8 SDK exists.
- Confirms Python 3.11 or 3.12 exists.
- Creates `python_ai_service/.venv`.
- Installs Flask, PyMuPDF, pdfplumber, MoviePy, NumPy, Pillow, Edge TTS, and FFmpeg support.
- Restores NuGet packages.
- Builds and verifies the ASP.NET application.
- Tests the Flask health, summary, quiz, and script contracts without changing the database.

Internet access is required during the first setup.

## Configure the existing SQL Server database

The repository does not contain a database connection string. Configure the existing SQL Server database through user secrets or an environment variable before starting the application. To store it for local development:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=SERVER_NAME;Database=EXISTING_DATABASE;Trusted_Connection=True;TrustServerCertificate=True"
```

To set it for only the current PowerShell session:

```powershell
$env:ConnectionStrings__DefaultConnection = "Server=.\SQLEXPRESS;Database=AdaptiveLearningSystemDb;Trusted_Connection=True;TrustServerCertificate=True"
```

For SQL authentication:

```powershell
$env:ConnectionStrings__DefaultConnection = "Server=SERVER_NAME;Database=AdaptiveLearningSystemDb;User Id=APP_USER;Password=YOUR_PASSWORD;Encrypt=True;TrustServerCertificate=True"
```

For SQL authentication, keep the password in user secrets or a protected environment variable. Do not place database credentials in `appsettings.json` or commit them to source control.

If the existing database is missing one of the manually designed additions, review and execute `Database/Scripts/extend_adaptive_schema.sql` in SQL Server Management Studio after backing up the database. Rerun this idempotent script when upgrading an existing installation so generated videos are linked to their source PDFs and the `UserNotification` table is created. It is not executed by the setup script.

## Start the system

```powershell
start.cmd
```

The ASP.NET hosted service detects and starts `python_ai_service/.venv/Scripts/python.exe` automatically. The default addresses are:

- ASP.NET HTTPS: `https://localhost:7280`
- Flask: `http://localhost:5000`

If HTTPS development certificates are not trusted, run once:

```powershell
dotnet dev-certs https --trust
```

## Verify later

Run this after copying the project, changing dependencies, or before a demonstration:

```powershell
verify.cmd
```

## Video generation requirements

- Edge TTS requires an active internet connection while generating narration.
- MoviePy uses the FFmpeg binary installed through `imageio-ffmpeg`; a separate FFmpeg installation is normally unnecessary.
- Generated videos are runtime files and are not copied between computers.

## Configure forgotten-password email

Remote users need SMTP delivery to receive password-reset links. Configure
`Smtp__Enabled`, `Smtp__Host`, `Smtp__Port`, `Smtp__EnableSsl`,
`Smtp__FromAddress`, `Smtp__Username`, and `Smtp__Password` as environment
variables before starting the application. Do not place real email credentials in
source-controlled settings files.

For a local Brevo configuration, run `configure-email.cmd` from the project root
and enter the verified sender email, SMTP login, and SMTP key. The command stores
the values outside the repository through .NET user secrets. Restart the
application after configuration.

When SMTP is unavailable in Development, the test reset link is displayed only
for direct localhost requests. Password-reset links are single-use and expire
after 30 minutes.

## Production note

For a hosted deployment, set `AiService__AutoStart=false` and run Flask separately with a production WSGI server. Restrict Flask to a private interface and do not expose its generation endpoints directly to the internet.
