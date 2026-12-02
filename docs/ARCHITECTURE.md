# AdaptiveLearningSystem Architecture

## 1. Solution structure

The solution contains two deployable processes and one SQL Server database:

```text
AdaptiveLearningSystem.sln
├── AdaptiveLearningSystem.csproj    ASP.NET Core MVC web application (.NET 8)
├── python_ai_service/               Flask AI/NLP microservice
└── AdaptiveLearningSystemDb         SQL Server database
```

For a larger production version, the MVC application can later be split into Domain, Application, Infrastructure, and Web class-library projects. For this undergraduate scope, feature folders inside one MVC project keep deployment and explanation straightforward while preserving separation of concerns.

## 2. Folder structure

```text
Controllers/              HTTP actions and workflow orchestration
Core/                     Role, status, and upload-limit constants
Data/                     EF Core DbContext and relationship configuration
Infrastructure/           Hosting, security, and logging implementations
Models/                   Persistent domain entities
Repositories/             Database access abstractions used by controllers
Services/                 Flask API client and contracts
Services/Dtos/            JSON transport models
Validation/               Reusable server-side validation
ViewModels/               Input/page-specific models
Views/                    Razor views using Bootstrap 5
wwwroot/                  CSS, JavaScript, and client libraries
python_ai_service/        Flask endpoints, PDF extraction, and NLP logic
docs/                     Architecture and integration documentation
```

## 3. Database architecture

SQL Server is accessed only by the MVC application through EF Core. Flask is stateless and never connects directly to the database.

```text
Role 1 ── * UserProfile 1 ── * PdfDocument 1 ── * Quiz 1 ── * Question 1 ── * AnswerOption
                 │                                      │             │
                 ├── 1 ── * QuizAttempt * ── 1 ─────────┘             │
                 │              ├── 1 ── * StudentAnswer * ───────────┘
                 │              └── 1 ── 0..1 Result
                 ├── 1 ── * VideoLesson * ── 1 Topic 1 ── * Question
                 ├── 1 ── * UserProgress * ── 1 Topic
                 └── 1 ── * ActivityLog       0..1 VideoLesson per progress row
```

Requested table-name mapping:

| Requested concept | Project entity/table |
|---|---|
| Users | `UserProfile` |
| Roles | `Role` |
| AcademicPdfs | `PdfDocument` |
| Topics | `Topic` |
| QuizQuestions | `Question` |
| QuizOptions | `AnswerOption` |
| QuizResults | `Result` |
| VideoLessons | `VideoLesson` (optionally linked to its source `PdfDocument`) |
| Notifications | `UserNotification` |
| UserProgress | `UserProgress` |
| ActivityLogs | `ActivityLog` |

Key rules:

- `UserProfile.Email` is unique.
- Each PDF belongs to its uploader; each quiz belongs to one PDF.
- Each answer option belongs to one question.
- Each attempt belongs to one student and one quiz.
- A question can have at most one answer per attempt (unique composite index).
- `StudentAnswer.SelectedAnswerOptionId` is an optional foreign key for MCQs.
- A quiz attempt has at most one result/recommendation.
- Scores use fixed SQL decimal precision and frequently queried dates/user keys are indexed.
- The database schema is managed externally. This application intentionally does not contain migrations and does not create, migrate, or alter the existing SQL Server database at startup.
- The existing database tables, columns, keys, constraints, and decimal types must match `ApplicationDbContext` and the entity models.
- `Database/Scripts/extend_adaptive_schema.sql` adds the missing tables and foreign keys manually; the application never executes this script.

## 4. Communication architecture

```text
Browser ── HTTPS/MVC + cookie auth ──> ASP.NET Core MVC
                                            │
                                            ├── EF Core/TDS ──> SQL Server
                                            │
                                            └── HTTP/JSON or multipart ──> Flask :5000
```

The MVC server is the trusted system boundary. It validates requests, enforces roles, stores data, and calls Flask with a typed `HttpClient`. PDF extraction uses multipart form data; quiz generation and summarization use JSON. Flask returns JSON DTOs. Timeouts, cancellation tokens, health checks, and error translation prevent a failed AI process from crashing the web workflow.

## 5. AI architecture

The current foundation uses explainable, deterministic NLP appropriate for a final-year prototype:

1. Layout-aware PDF extraction with PyMuPDF: plain text, heading levels, paragraphs, page numbers, and topics; pdfplumber remains a text-only fallback.
2. Text cleanup and sentence segmentation.
3. Keyword frequency extraction with stop-word removal.
4. MCQ, True/False, and Short Answer generation from keywords and source sentences.
5. Adaptive difficulty rules use the student's average across all attempts: a new student starts at Easy; average below 50 = Easy, 50–80 = Medium, and above 80 = Hard. The MVC quiz list prioritizes the recommended level, while Flask can apply the same thresholds when a score is supplied.
6. Extractive summarization and topic-based revision recommendations.
7. Complete video generation: summary → structured lesson script → Edge TTS narration → Pillow slides → MoviePy audio synchronization and MP4 rendering.

The Flask contract isolates AI implementation details. A later transformer/LLM model can replace `nlp.py` without changing controllers or the database, provided the JSON contract remains stable. Generated content must still be reviewed by an Admin before high-stakes use.

## 6. User roles

| Role | Permissions |
|---|---|
| Admin | Dashboard, upload/process PDFs, generate quizzes, inspect answer keys, view all results |
| Student | Browse/take quizzes, submit answers, view only their own attempts and recommendations |

The first registered account is bootstrapped as Admin; later public registrations are Students. For production, replace that bootstrap rule with a one-time seeded Admin or an invitation process.

## 7. Modules

- Account and access control: registration, login, logout, cookie authentication, role authorization.
- Password recovery: hashed single-use reset tokens, 30-minute expiry, configurable SMTP delivery, and authentication-cookie invalidation after reset.
- Content management: validated PDF upload, course metadata, SQL Server file storage, extraction status, display, download, and protected deletion.
- Quiz authoring: AI generation, question/options persistence, and Admin answer-key review.
- Assessment: quiz delivery, server-side answer validation, marking, score, and performance band.
- Adaptation: average-score difficulty selection, weak topics below 50% accuracy, strong topics at or above 70% accuracy, and personalized revision recommendations.
- Reporting: student result history and Admin activity dashboard.
- AI integration: health check, PDF extraction, quiz generation, and summarization APIs.
- Cross-cutting: validation, logging, exception handling, security headers, and data protection.

## 8. Data flow

### Content-to-quiz flow

```text
Admin uploads PDF → MVC validates/stores bytes → Flask extracts text
→ MVC stores extracted text/status → Admin requests quiz → Flask generates questions
→ MVC validates and persists quiz/questions/options → quiz becomes available
```

### Assessment/adaptation flow

```text
Student opens quiz → MVC loads questions without answer indicators → student submits
→ MVC verifies option IDs belong to their questions → MVC marks answers
→ attempt + correct/wrong answers are stored → average score, weak topics, strong topics, and performance band are calculated
→ Result stores a recommendation → Student sees feedback/history
```

### Deployment configuration

- Override `ConnectionStrings__DefaultConnection` for the target SQL Server instance.
- Apply schema changes directly through your approved SQL Server database-management process; EF migrations are intentionally disabled in this project.
- Run Flask in its own virtual environment from `python_ai_service/requirements.txt`.
- Set `AiService__BaseUrl` to the Flask service address.
- Configure `Smtp__Enabled`, `Smtp__Host`, `Smtp__FromAddress`, and SMTP credentials through environment variables to deliver password-reset email. When SMTP is disabled, a reset link is shown only in Development for local testing.
- Disable `AiService__AutoStart` when Flask is managed separately (IIS/service/container).
- Keep secrets and production connection strings in environment variables or a secret store, not source control.
