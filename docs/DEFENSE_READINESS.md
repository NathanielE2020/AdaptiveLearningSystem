# Final Year Project Defense Readiness

This document explains the improvements added to make the Adaptive Learning System easier to defend and demonstrate.

## 1. Clear Module Separation

The application is separated into focused folders:

```text
Controllers/              MVC request handling
Models/                   Database entities
ViewModels/               Form and page data models
Views/                    Razor UI pages
Data/                     Entity Framework Core DbContext
Services/                 External integrations, including Python AI service
Services/Dtos/            JSON response models from Flask
Core/                     Shared constants such as roles and PDF statuses
Validation/               Reusable validation attributes
Infrastructure/Logging/   Simple file logging provider
python_ai_service/        Flask AI microservice
docs/                     Defense and integration documentation
```

This separation makes it easy to explain what each part of the system does.

## 2. Simple Logging System

ASP.NET Core logs to:

- Console
- Debug output
- Daily file logs in `Logs/app-yyyyMMdd.log`

Important actions are logged:

- User registration and login
- PDF upload
- Python PDF extraction result
- Quiz generation
- Quiz submission
- Unauthorized result access attempts

The Flask AI service logs request timing to:

```text
python_ai_service/logs/ai-service.log
```

## 3. Input Validation

Validation is handled in both MVC and Flask.

MVC validation:

- Required fields in view models
- Email format validation
- Password length validation
- PDF-only upload validation
- Maximum PDF upload size of 10 MB
- Quiz difficulty restricted to `Easy`, `Medium`, or `Hard`
- Quiz submission checks that selected answers belong to the quiz

Flask validation:

- Missing PDF uploads return JSON errors
- Empty text returns JSON errors
- Quiz question counts are capped
- Summary sentence count is capped
- Large PDF uploads return a clear `413` JSON error

## 4. Basic Security

The system uses cookie authentication with role-based authorization.

Roles:

- `Admin`: manages PDFs, generates quizzes, and opens dashboard
- `Student`: takes quizzes and views their own results

Security decisions:

- The first registered user becomes `Admin`
- Later registered users become `Student`
- Users cannot choose their own role during registration
- Admin-only controllers/actions are protected with `[Authorize(Roles = ApplicationRoles.Admin)]`
- Students cannot view another student's result
- Anti-forgery validation is enabled on form posts
- Authentication cookie is HttpOnly and expires after two hours
- Basic security headers are added in `Program.cs`
- Passwords use salted PBKDF2-SHA256 hashes and are never stored as plain text
- Password-reset tokens are stored only as SHA-256 hashes, expire after 30 minutes, and can be used once
- Changing a password rotates the security stamp and invalidates existing authentication cookies
- Forgot-password responses do not reveal whether an email address is registered

## 5. Clean UI Structure

The UI is organized around the real workflow:

```text
Home
  -> Login/Register
  -> Admin: Upload PDF, Generate Quiz, Dashboard
  -> Student: Take Quiz, View Results
```

Navigation changes based on the signed-in user's role, so users only see actions they are allowed to perform.

## 6. Performance Considerations

The system includes simple performance protections:

- Read-only EF Core queries use `AsNoTracking()`
- Dashboard lists are limited with `Take(5)`
- Common sorting/filtering columns have indexes in `ApplicationDbContext`
- PDF uploads are limited to 10 MB
- Flask request body size is limited
- Python quiz and summary generation counts are capped
- The C# `HttpClient` integration has a timeout

## 7. Defense Talking Points

You can explain the system as:

1. Admin uploads a PDF.
2. MVC stores the PDF in SQL Server.
3. MVC calls Flask through `AIService.cs`.
4. Flask extracts text and returns JSON.
5. Admin generates a quiz from extracted text.
6. Student takes the quiz.
7. MVC stores answers, score, percentage, and recommendation.
8. Dashboard and Results pages show system activity.

The project demonstrates web development, database design, REST API integration, authentication, authorization, validation, and basic AI-assisted learning features.
