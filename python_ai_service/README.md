# Python AI Microservice

Flask REST API for the ASP.NET Core MVC Adaptive Learning System.

## Folder Structure

```text
python_ai_service/
  __init__.py
  app.py
  nlp.py
  pdf_utils.py
  video_utils.py
  requirements.txt
  README.md
  generated_videos/  # Runtime MP4 output; ignored by source control
```

## Setup

```powershell
cd python_ai_service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
python app.py
```

The service runs at `http://localhost:5000` by default.

## Endpoints

`POST /extract-pdf`

Multipart form upload using field name `file`.
pyth
Response:

```json
{
  "success": true,
  "text": "Extracted PDF text",
  "message": "Text extracted from PDF.",
  "pageCount": 3,
  "engine": "PyMuPDF",
  "headings": [
    { "text": "Introduction", "page": 1, "level": 1 }
  ],
  "paragraphs": [
    { "text": "The first academic paragraph...", "page": 1 }
  ],
  "topics": ["Introduction", "Adaptive Learning"]
}
```

PyMuPDF dictionary extraction uses layout order, font size, and bold flags to identify heading levels. Heading-only blocks are excluded from the paragraph list. Plain extracted text is retained for quiz generation, while ASP.NET stores both `ExtractedText` and the structured JSON metadata in `PdfDocument`.

`POST /generate-quiz`

Request:

```json
{
  "title": "Biology Chapter 4 Quiz",
  "text": "Source text from PDF",
  "difficulty": "Medium",
  "score": 72,
  "mcqCount": 5,
  "trueFalseCount": 3,
  "shortAnswerCount": 3
}
```

If `score` is supplied, adaptive difficulty is applied:

- score below 50 = `Easy`
- score from 50 to 80 = `Medium`
- score above 80 = `Hard`

Response:

```json
{
  "success": true,
  "generationMethod": "groq",
  "quizTitle": "Biology Chapter 4 Quiz",
  "difficulty": "Medium",
  "summary": "Short summary text.",
  "questions": [
    {
      "type": "MCQ",
      "question": "What concept best completes this idea?",
      "options": ["Cell", "Energy", "Process", "Evidence"],
      "correctAnswer": "Cell",
      "topic": "Cell"
    },
    {
      "type": "TrueFalse",
      "question": "True or False: The statement is mainly about Cell Structure.",
      "options": ["True", "False"],
      "correctAnswer": "True",
      "topic": "Cell Structure"
    },
    {
      "type": "ShortAnswer",
      "question": "Which key idea is described by this statement?",
      "options": [],
      "correctAnswer": "Cell",
      "topic": "Cell"
    }
  ]
}
```

`generationMethod` is `groq` for validated AI output, `rule-based` for source-derived fallback questions, or `none` when the material cannot support a quiz. The fallback does not invent generic answer choices; it reports failure when there are not enough source terms. Question counts are bounded to 10 MCQs, 5 True/False questions, and 5 Short Answer questions per request. Every response identifies the selected `Easy`, `Medium`, or `Hard` difficulty and returns all questions as JSON.

`POST /summarize-text`

Alias: `POST /summarize`

Request:

```json
{
  "text": "Long source text",
  "sentenceCount": 3
}
```

Response:

```json
{
  "success": true,
  "summary": "Short summary text.",
  "message": "Summary generated."
}
```

The service also supports compatibility aliases:

- `POST /api/pdf/extract-text`
- `POST /api/quiz/generate`

`POST /generate-script`

Creates a structured learning-video script from academic text.

```json
{
  "title": "Introduction to Cells",
  "text": "Source academic text...",
  "maxScenes": 6
}
```

The response contains a summary, ordered scenes, narration, on-screen text, and estimated duration.

`POST /generate-video`

Runs the complete learning-video pipeline:

```text
Source text → Summary → Lesson script → Edge TTS narration
→ Pillow educational illustrations and explanation slides → MoviePy synchronization → MP4 video
```

It renders a narrated MP4 lesson from supplied scenes or directly from source text:

```json
{
  "title": "Introduction to Cells",
  "voice": "en-US-JennyNeural",
  "rate": "+0%",
  "volume": "+0%",
  "pitch": "+0Hz",
  "scenes": [
    {
      "heading": "Cell Structure",
      "narration": "Cells contain specialized internal structures.",
      "onScreenText": "Cells contain specialized internal structures.",
      "durationSeconds": 6
    }
  ]
}
```

The response returns the summary, lesson script, selected voice, `videoUrl`, `filename`, `sceneCount`, and actual narrated `durationSeconds`. Generated scenes include a source-based visual type and keywords used to draw a concept map, process flow, comparison, hierarchy, or network diagram. Each slide remains visible for at least the length of its narration. Videos are limited to 8 scenes and 240 seconds, stored in `generated_videos/`, and removed after 24 hours. `GET /videos/<filename>` serves the generated MP4.

## Logging and Error Handling

- Requests, status codes, and elapsed time are logged to `logs/ai-service.log` with rotation.
- Validation failures return JSON with `success: false`, a safe message, and a suitable 4xx status.
- Missing video dependencies return `503`; rendering failures return `500` without exposing stack traces.
- Unhandled exceptions are logged server-side by the centralized Flask error handler.
- Upload requests are capped by `MAX_CONTENT_LENGTH` (16 MB by default).

## Video Requirements

Edge TTS uses Microsoft's online speech service, so narration requires network access. MoviePy uses FFmpeg through its imageio integration. Install every declared dependency before using `/generate-video`:

```powershell
pip install -r requirements.txt
```

Set `VIDEO_FONT_PATH` when a specific TrueType font should be used for video slides.
