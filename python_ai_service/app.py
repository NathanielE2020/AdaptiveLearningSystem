
import os
import sys
import json
import threading
import time
import uuid
from datetime import datetime, timezone

try:
    import fcntl
except ImportError:
    fcntl = None
from logging import Formatter, StreamHandler
from logging.handlers import RotatingFileHandler

# Application directory
BASE_DIR = os.path.dirname(os.path.abspath(__file__))

# Load Linux-compatible dependencies uploaded in vendor/
VENDOR_DIR = os.path.join(BASE_DIR, "vendor")
if sys.platform.startswith("linux") and os.path.isdir(VENDOR_DIR):
    sys.path.insert(0, VENDOR_DIR)

# Make the packaged Linux FFmpeg binary executable.
# ZIP extraction may not preserve its original Unix permissions.
if sys.platform.startswith("linux"):
    FFMPEG_PATH = os.path.join(
        VENDOR_DIR,
        "imageio_ffmpeg",
        "binaries",
        "ffmpeg-linux-x86_64-v9.0.2",
    )

    if os.path.isfile(FFMPEG_PATH):
        try:
            os.chmod(FFMPEG_PATH, 0o755)
            os.environ["IMAGEIO_FFMPEG_EXE"] = FFMPEG_PATH
            print("Packaged FFmpeg is ready: " + FFMPEG_PATH, flush=True)
        except OSError as exc:
            print("Could not set FFmpeg permissions: " + str(exc), flush=True)
    else:
        print("Packaged FFmpeg binary was not found: " + FFMPEG_PATH, flush=True)

# Flask dependencies
from flask import Flask, g, jsonify, request, send_from_directory, url_for
from werkzeug.exceptions import HTTPException
from werkzeug.utils import secure_filename

# Application modules
from nlp import GROQ_API_KEY, determine_difficulty, generate_quiz_from_text, summarize_text
from pdf_utils import extract_text_from_pdf
from video_utils import (
    DEFAULT_VOICE,
    MAX_SCENES,
    MAX_TOTAL_DURATION_SECONDS,
    NarrationError,
    VideoDependencyError,
    generate_script,
    normalize_scenes,
    render_video,
)

app = Flask(__name__)
app.config["MAX_CONTENT_LENGTH"] = int(os.getenv("MAX_CONTENT_LENGTH", 16 * 1024 * 1024))

DATA_DIR = os.environ.get(
    "ADAPTIVE_DATA_DIR",
    os.path.join(BASE_DIR, "adaptive_data")
)
JOB_DIRECTORY = os.path.join(DATA_DIR, "video_jobs")
GENERATED_VIDEO_DIRECTORY = os.path.join(DATA_DIR, "generated_videos")
RENDER_LOCK_PATH = os.path.join(DATA_DIR, "video_render.lock")

os.makedirs(JOB_DIRECTORY, exist_ok=True)
os.makedirs(GENERATED_VIDEO_DIRECTORY, exist_ok=True)

app.config["GENERATED_VIDEO_DIRECTORY"] = GENERATED_VIDEO_DIRECTORY
_LOCAL_RENDER_LOCK = threading.Lock()


def configure_logging():
    log_directory = os.path.join(os.path.dirname(__file__), "logs")
    os.makedirs(log_directory, exist_ok=True)

    formatter = Formatter("%(asctime)s [%(levelname)s] %(message)s")
    try:
        file_handler = RotatingFileHandler(
            os.path.join(log_directory, "ai-service.log"),
            maxBytes=1_000_000,
            backupCount=3,
        )
        file_handler.setFormatter(formatter)
        file_handler.setLevel("INFO")
        app.logger.addHandler(file_handler)
    except PermissionError:
        stream_handler = StreamHandler()
        stream_handler.setFormatter(formatter)
        stream_handler.setLevel("INFO")
        app.logger.addHandler(stream_handler)
        app.logger.warning("File logging is unavailable; using console logging.")

    app.logger.setLevel("INFO")


configure_logging()


def monitor_parent_process():
    parent_process_id = to_int(os.getenv("ADAPTIVE_PARENT_PROCESS_ID"), 0)
    if parent_process_id <= 0:
        return

    def parent_is_running():
        if os.name == "nt":
            import ctypes

            process_query_limited_information = 0x1000
            still_active = 259
            kernel32 = ctypes.windll.kernel32
            handle = kernel32.OpenProcess(
                process_query_limited_information,
                False,
                parent_process_id,
            )
            if not handle:
                return False
            try:
                exit_code = ctypes.c_ulong()
                return (
                    kernel32.GetExitCodeProcess(handle, ctypes.byref(exit_code))
                    and exit_code.value == still_active
                )
            finally:
                kernel32.CloseHandle(handle)

        try:
            os.kill(parent_process_id, 0)
            return True
        except OSError:
            return False

    def watch_parent():
        while parent_is_running():
            time.sleep(2)
        os._exit(0)

    threading.Thread(
        target=watch_parent,
        name="adaptive-parent-monitor",
        daemon=True,
    ).start()


def error_response(message, status_code=400):
    return jsonify({"success": False, "message": message}), status_code


@app.before_request
def start_request_timer():
    g.start_time = time.perf_counter()


@app.after_request
def log_request(response):
    elapsed_ms = (time.perf_counter() - getattr(g, "start_time", time.perf_counter())) * 1000
    app.logger.info(
        "%s %s -> %s in %.2f ms",
        request.method,
        request.path,
        response.status_code,
        elapsed_ms,
    )
    return response


@app.errorhandler(413)
def file_too_large(error):
    return error_response("The uploaded file is too large. Try a PDF smaller than the configured limit.", 413)


@app.errorhandler(Exception)
def unexpected_error(error):
    if isinstance(error, HTTPException):
        return error_response(error.description, error.code or 500)

    app.logger.exception("Unhandled AI service error")
    return error_response("The Python AI service hit an unexpected error.", 500)


def request_payload():
    data = request.get_json(silent=True)
    if isinstance(data, dict):
        return data

    return request.form.to_dict()


def to_int(value, default_value):
    try:
        return int(value)
    except (TypeError, ValueError):
        return default_value


def clamp_int(value, default_value, minimum, maximum):
    parsed_value = to_int(value, default_value)
    return max(minimum, min(parsed_value, maximum))


monitor_parent_process()


@app.get("/health")
def health():
    return jsonify(
        {
            "success": True,
            "message": "Python AI microservice is running.",
            "serviceVersion": "2026.07.28",
            "groqConfigured": bool(GROQ_API_KEY),
            "maxVideoDurationSeconds": MAX_TOTAL_DURATION_SECONDS,
            "maxScenes": MAX_SCENES,
            "narrationProviders": ["edge-neural"],
        }
    )


@app.post("/extract-pdf")
@app.post("/api/pdf/extract-text")
def extract_pdf():
    if "file" not in request.files:
        return error_response("Upload a PDF using the multipart field name 'file'.")

    uploaded_file = request.files["file"]
    if not uploaded_file.filename:
        return error_response("The uploaded file must have a filename.")

    if not uploaded_file.filename.lower().endswith(".pdf"):
        return error_response("Only PDF files are supported.")

    pdf_bytes = uploaded_file.read()
    if not pdf_bytes:
        return error_response("The uploaded PDF is empty.")
    if not pdf_bytes.startswith(b"%PDF-"):
        return error_response("The uploaded file does not have a valid PDF signature.")

    try:
        extraction = extract_text_from_pdf(pdf_bytes)
    except RuntimeError as exc:
        app.logger.warning("PDF text extraction failed: %s", str(exc)[:300])
        return error_response("The PDF could not be read. Use a valid text-based PDF.", 422)

    text = extraction["text"].strip()
    return jsonify(
        {
            "success": bool(text),
            "text": text,
            "message": "Text extracted from PDF." if text else "No readable text was found in the PDF.",
            "pageCount": extraction["page_count"],
            "engine": extraction["engine"],
            "headings": extraction["headings"],
            "paragraphs": extraction["paragraphs"],
            "topics": extraction["topics"],
        }
    )


@app.post("/generate-quiz")
@app.post("/api/quiz/generate")
def generate_quiz():
    data = request_payload()
    text = (data.get("text") or data.get("content") or "").strip()
    if not text:
        return error_response("Provide source text in the 'text' field.")

    title = (data.get("title") or "Generated Quiz").strip()
    score = data.get("score", data.get("previousScore", data.get("percentage")))
    difficulty = determine_difficulty(score=score, requested=data.get("difficulty"))
    mcq_count = clamp_int(data.get("mcqCount"), 5, 1, 10)
    true_false_count = clamp_int(data.get("trueFalseCount"), 3, 0, 5)
    short_answer_count = clamp_int(data.get("shortAnswerCount"), 3, 0, 5)

    quiz = generate_quiz_from_text(
        text=text,
        title=title,
        difficulty=difficulty,
        mcq_count=mcq_count,
        true_false_count=true_false_count,
        short_answer_count=short_answer_count,
    )

    return jsonify(quiz)


@app.post("/summarize-text")
@app.post("/summarize")
def summarize():
    data = request_payload()
    text = (data.get("text") or data.get("content") or "").strip()
    if not text:
        return error_response("Provide source text in the 'text' field.")

    sentence_count = clamp_int(data.get("sentenceCount"), 3, 1, 5)
    summary = summarize_text(text, sentence_count=sentence_count)

    return jsonify(
        {
            "success": True,
            "summary": summary,
            "message": "Summary generated.",
        }
    )


@app.post("/generate-script")
def create_script():
    data = request_payload()
    text = (data.get("text") or data.get("content") or "").strip()
    if not text:
        return error_response("Provide source text in the 'text' field.")

    title = (data.get("title") or "Learning Video").strip()
    max_scenes = clamp_int(data.get("maxScenes"), 6, 1, MAX_SCENES)
    target_duration_minutes = clamp_int(data.get("targetDurationMinutes"), 2, 1, 3)
    return jsonify(
        generate_script(
            text=text,
            title=title,
            max_scenes=max_scenes,
            target_duration_minutes=target_duration_minutes,
            subtopic=data.get("subtopic"),
        )
    )



def _video_job_path(job_id):
    return os.path.join(JOB_DIRECTORY, job_id + ".json")


def _save_video_job(job):
    path = _video_job_path(job["jobId"])
    temporary_path = path + "." + uuid.uuid4().hex + ".tmp"

    with open(temporary_path, "w", encoding="utf-8") as file:
        json.dump(job, file, ensure_ascii=False)

    os.replace(temporary_path, path)


def _load_video_job(job_id):
    path = _video_job_path(job_id)
    if not os.path.isfile(path):
        return None

    with open(path, "r", encoding="utf-8") as file:
        return json.load(file)


def _set_video_job_state(job, state, message, video=None):
    job["state"] = state
    job["message"] = message
    job["updatedAt"] = datetime.now(timezone.utc).isoformat()
    if video is not None:
        job["video"] = video
    _save_video_job(job)


def _process_video_job(job_id):
    with app.app_context():
        job = _load_video_job(job_id)
        if not job:
            app.logger.error("Video job record disappeared. JobId=%s", job_id)
            return

        try:
            with open(RENDER_LOCK_PATH, "a+") as lock_file:
                if fcntl is not None:
                    fcntl.flock(lock_file, fcntl.LOCK_EX)
                else:
                    _LOCAL_RENDER_LOCK.acquire()

                try:
                    job = _load_video_job(job_id)
                    if not job:
                        return

                    _set_video_job_state(
                        job,
                        "processing",
                        "Generating the lesson video and neural narration."
                    )

                    data = job["payload"]
                    title = (data.get("title") or "Learning Video").strip()
                    raw_scenes = data.get("scenes")
                    script = None

                    if not raw_scenes:
                        text = (data.get("text") or data.get("content") or "").strip()
                        if not text:
                            raise ValueError("Provide either scenes or source text.")

                        script = generate_script(
                            text=text,
                            title=title,
                            max_scenes=clamp_int(
                                data.get("maxScenes"), 6, 1, MAX_SCENES
                            ),
                            target_duration_minutes=clamp_int(
                                data.get("targetDurationMinutes"), 2, 1, 3
                            ),
                            subtopic=data.get("subtopic"),
                        )
                        raw_scenes = script["scenes"]

                    scenes = normalize_scenes(raw_scenes)

                    video = render_video(
                        title,
                        scenes,
                        app.config["GENERATED_VIDEO_DIRECTORY"],
                        voice=data.get("voice", DEFAULT_VOICE),
                        rate=data.get("rate", "-8%"),
                        volume=data.get("volume", "+8%"),
                        pitch=data.get("pitch", "+0Hz"),
                    )

                    public_base_url = data.get("_publicBaseUrl", "").rstrip("/")
                    if not public_base_url:
                        raise RuntimeError("The public video service URL was not supplied.")

                    video_result = {
                        "success": True,
                        "message": "Video generated successfully.",
                        "videoUrl": public_base_url + "/videos/" + video["filename"],
                        "filename": video["filename"],
                        "sceneCount": video["sceneCount"],
                        "durationSeconds": video["durationSeconds"],
                        "voice": video["voice"],
                        "narrationProvider": video["narrationProvider"],
                        "selectedSubtopic": (
                            script["selectedSubtopic"]
                            if script
                            else (data.get("subtopic") or "").strip()
                        ),
                        "summary": (
                            script["summary"]
                            if script
                            else data.get("summary", "")
                        ),
                        "lessonScript": scenes,
                    }

                    job = _load_video_job(job_id)
                    _set_video_job_state(
                        job,
                        "completed",
                        "Video generated successfully.",
                        video_result
                    )

                    app.logger.info(
                        "Background video job completed. JobId=%s Filename=%s",
                        job_id,
                        video["filename"]
                    )

                finally:
                    if fcntl is not None:
                        fcntl.flock(lock_file, fcntl.LOCK_UN)
                    else:
                        _LOCAL_RENDER_LOCK.release()

        except Exception as exc:
            app.logger.exception("Background video job failed. JobId=%s", job_id)
            job = _load_video_job(job_id)
            if job:
                _set_video_job_state(
                    job,
                    "failed",
                    str(exc)[:1000] or "Video generation failed."
                )


@app.post("/video-jobs")
def submit_video_job():
    data = request_payload()

    raw_scenes = data.get("scenes")
    source_text = (data.get("text") or data.get("content") or "").strip()

    if not raw_scenes and not source_text:
        return error_response("Provide either scenes or source text.")

    job_id = str(uuid.uuid4())
    data["_publicBaseUrl"] = (
        os.environ.get("ADAPTIVE_PUBLIC_BASE_URL", "").strip().rstrip("/")
        or request.url_root.rstrip("/")
    )

    now = datetime.now(timezone.utc).isoformat()
    job = {
        "jobId": job_id,
        "state": "queued",
        "message": "Video generation has been queued.",
        "createdAt": now,
        "updatedAt": now,
        "payload": data,
        "video": None,
    }

    _save_video_job(job)

    try:
        threading.Thread(
            target=_process_video_job,
            args=(job_id,),
            daemon=True,
            name="video-job-" + job_id[:8],
        ).start()
    except Exception:
        app.logger.exception("Could not start video job. JobId=%s", job_id)
        _set_video_job_state(job, "failed", "The video job could not be started.")
        return error_response("The video job could not be started.", 500)

    return jsonify({
        "success": True,
        "jobId": job_id,
        "state": "queued",
        "message": "Video generation queued.",
    }), 202


@app.get("/video-jobs/<job_id>")
def get_video_job(job_id):
    try:
        parsed_id = uuid.UUID(job_id)
    except (ValueError, TypeError, AttributeError):
        return error_response("Video job not found.", 404)

    if str(parsed_id) != job_id.lower():
        return error_response("Video job not found.", 404)

    job = _load_video_job(job_id)
    if not job:
        return error_response("Video job not found.", 404)

    if job.get("state") in {"queued", "processing"}:
        try:
            updated = datetime.fromisoformat(job["updatedAt"])
            age_seconds = (
                datetime.now(timezone.utc) - updated
            ).total_seconds()

            if age_seconds > 2700:
                _set_video_job_state(
                    job,
                    "failed",
                    "The video job stopped responding. Please submit it again."
                )
                job = _load_video_job(job_id)
        except (KeyError, TypeError, ValueError):
            pass

    return jsonify({
        "success": True,
        "jobId": job["jobId"],
        "state": job["state"],
        "message": job.get("message", ""),
        "video": job.get("video"),
    })



@app.post("/generate-video")
def create_video():
    data = request_payload()
    title = (data.get("title") or "Learning Video").strip()
    raw_scenes = data.get("scenes")
    script = None

    if not raw_scenes:
        text = (data.get("text") or data.get("content") or "").strip()
        if not text:
            return error_response("Provide either 'scenes' or source 'text'.")
        script = generate_script(
            text=text,
            title=title,
            max_scenes=clamp_int(data.get("maxScenes"), 6, 1, MAX_SCENES),
            target_duration_minutes=clamp_int(
                data.get("targetDurationMinutes"),
                2,
                1,
                3,
            ),
            subtopic=data.get("subtopic"),
        )
        raw_scenes = script["scenes"]

    try:
        scenes = normalize_scenes(raw_scenes)
        video = render_video(
            title,
            scenes,
            app.config["GENERATED_VIDEO_DIRECTORY"],
            voice=data.get("voice", DEFAULT_VOICE),
            rate=data.get("rate", "-8%"),
            volume=data.get("volume", "+8%"),
            pitch=data.get("pitch", "+0Hz"),
        )
    except ValueError as exc:
        return error_response(str(exc))
    except VideoDependencyError as exc:
        app.logger.exception("Video generation dependency error")
        return error_response(str(exc), 503)
    except NarrationError as exc:
        app.logger.exception("Voice narration failed")
        return error_response(str(exc), 502)
    except Exception:
        app.logger.exception("Video rendering failed")
        return error_response("The video could not be rendered.", 500)

    return (
        jsonify(
            {
                "success": True,
                "message": "Video generated successfully.",
                "videoUrl": url_for("download_video", filename=video["filename"], _external=True),
                "filename": video["filename"],
                "sceneCount": video["sceneCount"],
                "durationSeconds": video["durationSeconds"],
                "voice": video["voice"],
                "narrationProvider": video["narrationProvider"],
                "selectedSubtopic": (
                    script["selectedSubtopic"]
                    if script
                    else (data.get("subtopic") or "").strip()
                ),
                "summary": script["summary"] if script else data.get("summary", ""),
                "lessonScript": scenes,
            }
        ),
        201,
    )


@app.route("/videos/<filename>", methods=["GET", "DELETE"])
def download_video(filename):
    if not filename.endswith(".mp4") or len(filename) != 36:
        return error_response("Video not found.", 404)

    file_id = filename[:-4]
    try:
        parsed_id = uuid.UUID(hex=file_id)
    except ValueError:
        return error_response("Video not found.", 404)
    if parsed_id.hex != file_id.lower():
        return error_response("Video not found.", 404)

    if request.method == "DELETE":
        video_path = os.path.join(app.config["GENERATED_VIDEO_DIRECTORY"], filename)
        if not os.path.isfile(video_path):
            return error_response("Video not found.", 404)
        os.remove(video_path)
        return jsonify({"success": True, "message": "Video media deleted."})

    as_attachment = str(request.args.get("download", "")).lower() in {"1", "true", "yes"}
    requested_name = secure_filename(request.args.get("name", "learning-video.mp4"))
    download_name = requested_name if requested_name.lower().endswith(".mp4") else f"{requested_name}.mp4"
    return send_from_directory(
        app.config["GENERATED_VIDEO_DIRECTORY"],
        filename,
        as_attachment=as_attachment,
        download_name=download_name,
    )


if __name__ == "__main__":
    host = os.getenv("FLASK_RUN_HOST", "127.0.0.1")
    port = int(os.getenv("FLASK_RUN_PORT", "5000"))
    debug = os.getenv("FLASK_DEBUG", "0") == "1"
    app.run(host=host, port=port, debug=debug)

