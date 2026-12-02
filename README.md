# Adaptive Learning System

ASP.NET Core MVC (.NET 8), SQL Server, and Python Flask foundation for adaptive PDF-based learning, quizzes, recommendations, and generated video lessons.

## How the system works

The system turns a student's PDF study material into interactive learning resources:

1. A student creates an account, signs in, and uploads a PDF.
2. The system reads the PDF and extracts its text and main headings.
3. The student can generate a quiz from the material. Quiz questions are based on the selected PDF, not on unrelated information.
4. After the student submits a quiz, the system marks it, records the result, identifies strong and weak topics, and recommends a suitable difficulty level.
5. The student can also generate a short narrated video lesson. They can choose a lesson focus from the PDF, the video duration, and a narrator.
6. A large PDF can produce different videos because each video may focus on a different section of the same document.
7. Every student can access only their own PDFs, quizzes, results, videos, and notifications. Administrators can review the whole system.
8. If uploaded material violates policy, an administrator can remove it together with its related learning records. The owner receives a notification explaining the reason.
9. When an administrator removes an individual quiz or video, they must provide a reason. The owner is notified, and the action is retained in the activity log for accountability.

The ASP.NET Core application manages the website, users, permissions, and learning workflow. The Python service handles PDF text processing and AI content generation. SQL Server stores accounts, documents, quizzes, results, videos, progress, notifications, and audit records.

### Short presentation explanation

> The Adaptive Learning System helps students learn from their own PDF materials. It extracts the PDF content and uses it to create quizzes, learning recommendations, and short narrated video lessons. The system adapts to quiz performance by showing strong and weak areas, while protecting each student's data. Administrators supervise uploaded content and can remove prohibited material through an audited process.

## Features

- Upload and extract learning content from text-based PDF files.
- Require strong account passwords containing uppercase and lowercase letters, a number, and a special character.
- Recover forgotten passwords through a hashed, single-use email link that expires after 30 minutes.
- Keep each student's PDFs, generated quizzes, results, and videos isolated from other student accounts; administrators retain system-wide access.
- Let administrators remove prohibited PDFs through an audited policy workflow that also removes linked quizzes, attempts, answers, results, videos, progress, and generated media.
- Require a recorded reason when an administrator removes an individual quiz or video, notify its owner, and retain the action in the activity log.
- Keep persistent per-user notifications with an unread indicator; owners are notified with the recorded reason when an administrator removes their material for a policy violation.
- Generate adaptive quizzes from prepared study material.
- Create narrated video lessons lasting approximately one to three minutes.
- Add PDF-topic-based visual explanations to video scenes, including concept maps, process flows, comparisons, hierarchies, and network diagrams.
- Keep detailed explanations in the narration while showing concise source-based points beside each visual.
- Generate multiple tutorials from one large PDF by selecting a specific subtopic.
- Use **Random subtopic** to choose a different focus while avoiding the previous random choice when possible.
- Use **Full PDF overview** to generate a general lesson instead.
- Automatically include the chosen subtopic in the generated video title.
- Wrap complete explanation text on each slide and reduce the font size when necessary instead of shortening it with ellipses.
- Choose between Jenny, Guy, Sonia, and Ryan Edge neural narrators.

## Video narration

Video generation uses the selected Microsoft Edge neural voice for every scene. Narration requests are processed sequentially and retried up to four times to reduce temporary service and rate-limit failures.

The application does not silently replace the selected narrator with the default Windows voice. If the neural speech service cannot be reached after all retry attempts, the video job fails with a clear message so it can be retried when internet access is available.

Previously generated videos are not modified when video settings or rendering code changes. Generate a new video to apply a different narrator, subtopic, or slide layout.

## Forgotten-password email setup

Password-reset links are delivered through an SMTP email account. Keep its
credentials outside `appsettings.json`. For Brevo, run:

```powershell
configure-email.cmd
```

Enter the verified sender email, Brevo SMTP login, and SMTP key when prompted.
The key is entered as hidden text and stored outside the repository using .NET
user secrets. Restart the application after saving the settings.

For another SMTP provider or a hosted deployment, set these environment variables
before starting the application:

```powershell
$env:Smtp__Enabled = "true"
$env:Smtp__Host = "YOUR_SMTP_HOST"
$env:Smtp__Port = "587"
$env:Smtp__EnableSsl = "true"
$env:Smtp__FromAddress = "YOUR_SENDER_EMAIL"
$env:Smtp__Username = "YOUR_SMTP_USERNAME"
```

Use the SMTP details supplied by the chosen email provider. When SMTP is disabled,
a development reset link is shown only when the application is opened directly
through localhost. It is never exposed through a public tunnel.

## Quick start on Windows

```powershell
setup.cmd
$env:ConnectionStrings__DefaultConnection = "YOUR EXISTING SQL SERVER CONNECTION STRING"
start.cmd
```

See [docs/SETUP_WINDOWS.md](docs/SETUP_WINDOWS.md) for complete installation, SQL Server, verification, and deployment instructions.

The project intentionally contains no EF migrations and never creates or migrates the database automatically.

After updating an existing installation, back up the database and rerun
`Database/Scripts/extend_adaptive_schema.sql`. The idempotent script adds the
`UserNotification` table and the PDF-to-video relationship needed for policy
removal. It safely links older videos only when one source PDF can be identified
without ambiguity.
