import asyncio
import hashlib
import os
import re
import shutil
import tempfile
import time
import uuid
from collections import Counter
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

try:
    from nlp import clean_text, split_sentences, summarize_text
except ImportError:
    from .nlp import clean_text, split_sentences, summarize_text


VIDEO_WIDTH = 1280
VIDEO_HEIGHT = 720
MAX_SCENES = 8
MAX_TOTAL_DURATION_SECONDS = 240
DEFAULT_SCENE_DURATION_SECONDS = 10
DEFAULT_VOICE = "en-US-JennyNeural"
NARRATION_WORDS_PER_MINUTE = 135
VISUAL_STOP_WORDS = {
    "about", "after", "again", "also", "among", "because", "before", "being",
    "between", "both", "could", "does", "during", "each", "from", "have",
    "connect", "connected", "connects", "contain", "contains", "include",
    "includes", "into", "itself", "main", "more", "most", "other", "over",
    "provide", "provides", "same",
    "should", "some", "such", "than", "that", "their", "them", "then",
    "there", "these", "they", "this", "through", "under", "using", "very",
    "what", "when", "where", "which", "while", "with", "would", "your",
}


class VideoDependencyError(RuntimeError):
    pass


class NarrationError(RuntimeError):
    pass


def generate_script(
    text,
    title="Learning Video",
    max_scenes=6,
    target_duration_minutes=2,
    subtopic=None,
):
    cleaned_text = clean_text(text)
    selected_subtopic = clean_text(subtopic)
    focused_text = (
        _focus_text_on_subtopic(cleaned_text, selected_subtopic)
        if selected_subtopic
        else cleaned_text
    )
    sentences = split_sentences(focused_text)
    if not sentences:
        sentences = [focused_text]

    target_minutes = _bounded_int(target_duration_minutes, 2, 1, 3)
    scene_count = max(1, min(int(max_scenes), MAX_SCENES, len(sentences)))
    sentence_groups = _group_sentences(sentences, scene_count)
    target_word_count = int(target_minutes * NARRATION_WORDS_PER_MINUTE * 0.9)
    words_per_scene = max(20, target_word_count // scene_count)
    scenes = []
    for index, sentence_group in enumerate(sentence_groups, start=1):
        narration = _teaching_narration(sentence_group, words_per_scene)
        if index == 1:
            narration = f"Welcome to {title}. Let us explore the main ideas together. {narration}"
            heading = selected_subtopic or "Lesson Overview"
        elif index == scene_count:
            narration = (
                f"{narration} Review this idea in the source material, then test your "
                "understanding with a practice quiz."
            )
            heading = "Review and Next Steps"
        else:
            heading = _topic_heading(sentence_group, index)

        visual_keywords = _visual_keywords_for_scene(heading, sentence_group)
        on_screen_text = _screen_text_for_scene(sentence_group)

        estimated_duration = max(
            8,
            min(42, round(len(narration.split()) * 60 / NARRATION_WORDS_PER_MINUTE) + 2),
        )
        scenes.append(
            {
                "order": index,
                "heading": heading,
                "narration": narration,
                "onScreenText": on_screen_text,
                "durationSeconds": estimated_duration,
                "visualType": _choose_visual_type(
                    f"{heading} {' '.join(sentence_group)}"
                ),
                "visualKeywords": visual_keywords,
            }
        )

    return {
        "success": True,
        "title": title,
        "selectedSubtopic": selected_subtopic,
        "summary": summarize_text(focused_text, sentence_count=min(3, scene_count)),
        "scenes": scenes,
        "estimatedDurationSeconds": sum(scene["durationSeconds"] for scene in scenes),
    }


def normalize_scenes(raw_scenes):
    if not isinstance(raw_scenes, list) or not raw_scenes:
        raise ValueError("Provide at least one video scene.")

    scenes = []
    total_duration = 0
    for index, raw_scene in enumerate(raw_scenes[:MAX_SCENES], start=1):
        if not isinstance(raw_scene, dict):
            raise ValueError("Each video scene must be a JSON object.")

        narration = clean_text(raw_scene.get("narration") or raw_scene.get("text") or "")
        on_screen_text = clean_text(raw_scene.get("onScreenText") or narration)
        if not on_screen_text:
            raise ValueError(f"Scene {index} must contain text or narration.")

        duration = _bounded_int(raw_scene.get("durationSeconds"), DEFAULT_SCENE_DURATION_SECONDS, 4, 45)
        total_duration += duration
        if total_duration > MAX_TOTAL_DURATION_SECONDS:
            raise ValueError(f"Total video duration cannot exceed {MAX_TOTAL_DURATION_SECONDS} seconds.")

        scenes.append(
            {
                "order": index,
                "heading": clean_text(raw_scene.get("heading") or f"Key Point {index}"),
                "narration": narration or on_screen_text,
                "onScreenText": on_screen_text,
                "durationSeconds": duration,
                "visualType": clean_text(raw_scene.get("visualType")) or
                    _choose_visual_type(f"{raw_scene.get('heading', '')} {narration}"),
                "visualKeywords": _normalize_visual_keywords(
                    raw_scene.get("visualKeywords"),
                    f"{raw_scene.get('heading', '')} {on_screen_text}",
                ),
            }
        )

    return scenes


def render_video(
    title,
    scenes,
    output_directory,
    voice=DEFAULT_VOICE,
    rate="+0%",
    volume="+0%",
    pitch="+0Hz",
):
    voice, rate, volume, pitch = normalize_voice_settings(voice, rate, volume, pitch)

    try:
        import numpy as np
        from moviepy import AudioFileClip, ImageClip, concatenate_videoclips
        from moviepy.audio.fx import AudioFadeIn, AudioFadeOut, AudioNormalize
    except ImportError as exc:
        raise VideoDependencyError("Video dependencies are unavailable. Install requirements.txt and try again.") from exc

    output_path = Path(output_directory)
    output_path.mkdir(parents=True, exist_ok=True)
    _remove_expired_videos(output_path)

    filename = f"{uuid.uuid4().hex}.mp4"
    destination = output_path / filename
    clips = []
    audio_clips = []
    source_audio_clips = []
    final_clip = None
    final_duration = 0
    audio_directory = Path(tempfile.mkdtemp(prefix="adaptive-video-audio-"))

    try:
        narration_jobs = [
            (
                scene["narration"],
                audio_directory / f"scene-{scene['order']}.mp3",
            )
            for scene in scenes
        ]
        narration_provider = _generate_narrations(
            narration_jobs,
            voice=voice,
            rate=rate,
            volume=volume,
            pitch=pitch,
        )

        elapsed_duration = 0
        for scene in scenes:
            audio_path = audio_directory / f"scene-{scene['order']}.mp3"
            source_audio_clip = AudioFileClip(str(audio_path))
            source_audio_clips.append(source_audio_clip)
            audio_clip = source_audio_clip.with_effects(
                [
                    AudioNormalize(),
                    AudioFadeIn(0.08),
                    AudioFadeOut(0.18),
                ]
            )
            audio_clips.append(audio_clip)

            scene_duration = max(float(scene["durationSeconds"]), audio_clip.duration + 0.8)
            elapsed_duration += scene_duration
            if elapsed_duration > MAX_TOTAL_DURATION_SECONDS:
                raise ValueError(f"Narrated video duration cannot exceed {MAX_TOTAL_DURATION_SECONDS} seconds.")

            image = _render_scene_image(title, scene, len(scenes))
            clip = ImageClip(np.asarray(image), duration=scene_duration).with_audio(audio_clip)
            clips.append(clip)

        final_clip = concatenate_videoclips(clips, method="compose")
        final_duration = round(final_clip.duration, 2)
        final_clip.write_videofile(
            str(destination),                         
            temp_audiofile_path=str(audio_directory),	
            fps=24,
            codec="libx264",
            audio=True,
            audio_codec="aac",
            audio_fps=48000,
            audio_bitrate="192k",
            bitrate="2500k",
            preset="veryfast",
            pixel_format="yuv420p",
            ffmpeg_params=["-movflags", "+faststart"],
            logger=None,
        )
    except Exception:
        destination.unlink(missing_ok=True)
        raise
    finally:
        if final_clip is not None:
            final_clip.close()
        for clip in clips:
            clip.close()
        for audio_clip in audio_clips:
            audio_clip.close()
        for source_audio_clip in source_audio_clips:
            source_audio_clip.close()
        shutil.rmtree(audio_directory, ignore_errors=True)

    return {
        "filename": filename,
        "durationSeconds": final_duration,
        "sceneCount": len(scenes),
        "voice": voice,
        "narrationProvider": narration_provider,
    }


def normalize_voice_settings(voice, rate, volume, pitch):
    voice = str(voice or DEFAULT_VOICE).strip()
    rate = str(rate or "+0%").strip()
    volume = str(volume or "+0%").strip()
    pitch = str(pitch or "+0Hz").strip()

    if len(voice) > 100 or not re.fullmatch(
        r"[A-Za-z]{2,3}(?:-[A-Za-z]{2,4}){1,2}-[A-Za-z0-9]+Neural",
        voice,
    ):
        raise ValueError("Voice must be a valid Edge TTS neural voice name.")
    if not re.fullmatch(r"[+-]\d{1,3}%", rate):
        raise ValueError("Narration rate must use a value such as '+0%' or '-10%'.")
    if not re.fullmatch(r"[+-]\d{1,3}%", volume):
        raise ValueError("Narration volume must use a value such as '+0%' or '-10%'.")
    if not re.fullmatch(r"[+-]\d{1,3}Hz", pitch):
        raise ValueError("Narration pitch must use a value such as '+0Hz' or '-10Hz'.")
    if abs(int(rate[:-1])) > 100 or abs(int(volume[:-1])) > 100 or abs(int(pitch[:-2])) > 100:
        raise ValueError("Narration rate, volume, and pitch adjustments must be between -100 and +100.")
    return voice, rate, volume, pitch


def _generate_narrations(jobs, voice, rate, volume, pitch):
    try:
        import edge_tts
    except ImportError as exc:
        raise VideoDependencyError("Edge TTS is unavailable. Install requirements.txt and try again.") from exc

    async def save_all_audio():
        # Edge can reject bursts of simultaneous synthesis requests. Keeping
        # concurrency low makes the chosen neural voice much more reliable.
        semaphore = asyncio.Semaphore(1)

        async def save_audio(text, destination):
            last_error = None
            for attempt in range(4):
                try:
                    async with semaphore:
                        communicator = edge_tts.Communicate(
                            text=text,
                            voice=voice,
                            rate=rate,
                            volume=volume,
                            pitch=pitch,
                        )
                        await asyncio.wait_for(
                            communicator.save(str(destination)),
                            timeout=60,
                        )
                    return
                except Exception as exc:
                    last_error = exc
                    destination.unlink(missing_ok=True)
                    if attempt < 3:
                        await asyncio.sleep(2 ** attempt)
            raise last_error

        await asyncio.gather(
            *(save_audio(text, destination) for text, destination in jobs)
        )

    try:
        asyncio.run(save_all_audio())
        return "edge-neural"
    except Exception as online_error:
        for _, destination in jobs:
            destination.unlink(missing_ok=True)
        raise NarrationError(
            f"The selected neural voice '{voice}' could not be reached after "
            "four attempts. Check the internet connection and retry."
        ) from online_error


def _render_scene_image(title, scene, total_scenes):
    image = Image.new("RGB", (VIDEO_WIDTH, VIDEO_HEIGHT), color=(15, 23, 42))
    draw = ImageDraw.Draw(image)
    title_font = _load_font(30)
    heading_font = _load_font(43)
    label_font = _load_font(24)

    draw.rectangle((0, 0, 18, VIDEO_HEIGHT), fill=(20, 184, 166))
    draw.ellipse((1050, -170, 1390, 170), fill=(17, 45, 62))
    fitted_title_font = _fit_single_line_font(draw, title, title_font, 850, 20)
    draw.text((70, 48), clean_text(title), font=fitted_title_font, fill=(148, 163, 184))
    draw.rounded_rectangle((1055, 42, 1205, 88), radius=20, fill=(20, 184, 166))
    scene_label = f"{scene['order']} / {total_scenes}"
    draw.text((1094, 50), scene_label, font=label_font, fill=(7, 35, 35))

    fitted_heading_font = _fit_single_line_font(
        draw,
        scene["heading"],
        heading_font,
        VIDEO_WIDTH - 140,
        24,
    )
    draw.text((70, 128), scene["heading"], font=fitted_heading_font, fill=(255, 255, 255))

    text_panel = (58, 210, 720, VIDEO_HEIGHT - 108)
    draw.rounded_rectangle(
        text_panel,
        radius=18,
        fill=(24, 38, 59),
        outline=(51, 65, 85),
        width=2,
    )
    draw.text((84, 232), "EXPLANATION", font=label_font, fill=(45, 212, 191))

    body_text, body_font, body_spacing = _fit_body_text(
        draw,
        scene["onScreenText"],
        maximum_width=610,
        maximum_height=285,
    )
    draw.multiline_text(
        (84, 282),
        body_text,
        font=body_font,
        fill=(226, 232, 240),
        spacing=body_spacing,
    )

    visual_panel = (744, 210, VIDEO_WIDTH - 58, VIDEO_HEIGHT - 108)
    draw.rounded_rectangle(
        visual_panel,
        radius=18,
        fill=(19, 48, 66),
        outline=(45, 212, 191),
        width=2,
    )
    draw.text((770, 232), "VISUAL EXPLANATION", font=label_font, fill=(94, 234, 212))
    _render_educational_visual(
        draw,
        scene.get("visualType", "concept"),
        scene.get("visualKeywords") or
            _extract_visual_keywords(
                f"{scene['heading']} {scene['onScreenText']}",
                maximum=5,
            ),
        (770, 280, VIDEO_WIDTH - 84, VIDEO_HEIGHT - 140),
    )

    progress_left = 70
    progress_right = VIDEO_WIDTH - 70
    progress_top = VIDEO_HEIGHT - 58
    progress_width = progress_right - progress_left
    draw.rounded_rectangle(
        (progress_left, progress_top, progress_right, progress_top + 10),
        radius=5,
        fill=(51, 65, 85),
    )
    draw.rounded_rectangle(
        (
            progress_left,
            progress_top,
            progress_left + int(progress_width * scene["order"] / total_scenes),
            progress_top + 10,
        ),
        radius=5,
        fill=(20, 184, 166),
    )
    return image


def _render_educational_visual(draw, visual_type, keywords, bounds):
    keywords = [clean_text(keyword) for keyword in keywords if clean_text(keyword)]
    if not keywords:
        keywords = ["Main Idea", "Details", "Application"]

    if visual_type == "process":
        _draw_process_visual(draw, keywords, bounds)
    elif visual_type == "comparison":
        _draw_comparison_visual(draw, keywords, bounds)
    elif visual_type == "network":
        _draw_network_visual(draw, keywords, bounds)
    elif visual_type == "hierarchy":
        _draw_hierarchy_visual(draw, keywords, bounds)
    else:
        _draw_concept_visual(draw, keywords, bounds)


def _draw_process_visual(draw, keywords, bounds):
    left, top, right, bottom = bounds
    items = keywords[:4]
    box_height = 54
    gap = 18
    total_height = len(items) * box_height + max(0, len(items) - 1) * gap
    y = top + max(0, (bottom - top - total_height) // 2)
    for index, keyword in enumerate(items):
        box = (left + 42, y, right - 42, y + box_height)
        _draw_keyword_box(draw, box, keyword, fill=(13, 116, 144))
        if index < len(items) - 1:
            center_x = (left + right) // 2
            arrow_top = y + box_height + 3
            draw.line((center_x, arrow_top, center_x, arrow_top + gap - 5), fill=(94, 234, 212), width=4)
            draw.polygon(
                (
                    (center_x - 7, arrow_top + gap - 10),
                    (center_x + 7, arrow_top + gap - 10),
                    (center_x, arrow_top + gap - 2),
                ),
                fill=(94, 234, 212),
            )
        y += box_height + gap


def _draw_comparison_visual(draw, keywords, bounds):
    left, top, right, bottom = bounds
    center = (left + right) // 2
    draw.line((center, top + 20, center, bottom - 10), fill=(71, 85, 105), width=2)
    draw.text((left + 45, top + 4), "OPTION A", font=_load_font(18), fill=(94, 234, 212))
    draw.text((center + 45, top + 4), "OPTION B", font=_load_font(18), fill=(125, 211, 252))
    left_items = keywords[::2][:2] or keywords[:1]
    right_items = keywords[1::2][:2] or keywords[-1:]
    for column_left, column_right, items, color in (
        (left + 8, center - 12, left_items, (13, 116, 144)),
        (center + 12, right - 8, right_items, (30, 64, 175)),
    ):
        y = top + 62
        for keyword in items:
            _draw_keyword_box(
                draw,
                (column_left, y, column_right, y + 76),
                keyword,
                fill=color,
            )
            y += 94


def _draw_network_visual(draw, keywords, bounds):
    left, top, right, bottom = bounds
    center_x = (left + right) // 2
    center_y = (top + bottom) // 2
    positions = [
        (left + 62, top + 28),
        (right - 62, top + 28),
        (left + 62, bottom - 42),
        (right - 62, bottom - 42),
    ]
    for position in positions[:max(0, min(4, len(keywords) - 1))]:
        draw.line((center_x, center_y, position[0], position[1]), fill=(45, 212, 191), width=4)
    _draw_keyword_box(
        draw,
        (center_x - 92, center_y - 43, center_x + 92, center_y + 43),
        keywords[0],
        fill=(13, 148, 136),
    )
    for keyword, (x, y) in zip(keywords[1:5], positions):
        _draw_keyword_box(
            draw,
            (x - 58, y - 31, x + 58, y + 31),
            keyword,
            fill=(30, 64, 175),
        )


def _draw_hierarchy_visual(draw, keywords, bounds):
    left, top, right, bottom = bounds
    center_x = (left + right) // 2
    root_box = (center_x - 105, top + 12, center_x + 105, top + 78)
    _draw_keyword_box(draw, root_box, keywords[0], fill=(13, 148, 136))
    children = keywords[1:4] or ["Details", "Example"]
    child_width = max(90, (right - left - 28 * (len(children) - 1)) // len(children))
    child_y = bottom - 84
    total_width = len(children) * child_width + (len(children) - 1) * 28
    child_x = left + (right - left - total_width) // 2
    junction_y = top + 120
    draw.line((center_x, root_box[3], center_x, junction_y), fill=(94, 234, 212), width=3)
    for keyword in children:
        box_center = child_x + child_width // 2
        draw.line((center_x, junction_y, box_center, junction_y), fill=(94, 234, 212), width=3)
        draw.line((box_center, junction_y, box_center, child_y), fill=(94, 234, 212), width=3)
        _draw_keyword_box(
            draw,
            (child_x, child_y, child_x + child_width, child_y + 62),
            keyword,
            fill=(13, 116, 144),
        )
        child_x += child_width + 28


def _draw_concept_visual(draw, keywords, bounds):
    left, top, right, bottom = bounds
    center_x = (left + right) // 2
    center_y = (top + bottom) // 2
    satellites = [
        (left + 70, top + 45),
        (right - 70, top + 45),
        (left + 70, bottom - 48),
        (right - 70, bottom - 48),
    ]
    for keyword, (x, y) in zip(keywords[1:5], satellites):
        draw.line((center_x, center_y, x, y), fill=(71, 171, 164), width=3)
        _draw_keyword_box(
            draw,
            (x - 64, y - 31, x + 64, y + 31),
            keyword,
            fill=(30, 64, 175),
        )
    _draw_keyword_box(
        draw,
        (center_x - 105, center_y - 48, center_x + 105, center_y + 48),
        keywords[0],
        fill=(13, 148, 136),
    )


def _draw_keyword_box(draw, bounds, text, fill):
    draw.rounded_rectangle(
        bounds,
        radius=14,
        fill=fill,
        outline=(153, 246, 228),
        width=2,
    )
    maximum_width = max(30, bounds[2] - bounds[0] - 16)
    maximum_height = max(20, bounds[3] - bounds[1] - 12)
    font = _fit_text_box_font(
        draw,
        text,
        maximum_width,
        maximum_height,
        start_size=22,
        minimum_size=12,
    )
    lines = _wrap_text_to_width(draw, text, font, maximum_width)
    rendered = "\n".join(lines)
    text_bounds = draw.multiline_textbbox((0, 0), rendered, font=font, spacing=3, align="center")
    text_width = text_bounds[2] - text_bounds[0]
    text_height = text_bounds[3] - text_bounds[1]
    x = bounds[0] + (bounds[2] - bounds[0] - text_width) // 2
    y = bounds[1] + (bounds[3] - bounds[1] - text_height) // 2 - text_bounds[1]
    draw.multiline_text(
        (x, y),
        rendered,
        font=font,
        fill=(240, 253, 250),
        spacing=3,
        align="center",
    )


def _load_font(size):
    candidates = [
        os.getenv("VIDEO_FONT_PATH"),
        r"C:\Windows\Fonts\segoeui.ttf",
        "arial.ttf",
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
    ]
    for candidate in candidates:
        if not candidate:
            continue
        try:
            return ImageFont.truetype(candidate, size=size)
        except OSError:
            continue
    return ImageFont.load_default()


def _fit_single_line_font(draw, value, starting_font, maximum_width, minimum_size):
    value = clean_text(value)
    if draw.textbbox((0, 0), value, font=starting_font)[2] <= maximum_width:
        return starting_font
    starting_size = getattr(starting_font, "size", 30)
    for font_size in range(starting_size - 2, minimum_size - 1, -2):
        font = _load_font(font_size)
        bounds = draw.textbbox((0, 0), value, font=font)
        if bounds[2] - bounds[0] <= maximum_width:
            return font
    return _load_font(minimum_size)


def _fit_text_box_font(
    draw,
    value,
    maximum_width,
    maximum_height,
    start_size,
    minimum_size,
):
    for font_size in range(start_size, minimum_size - 1, -2):
        font = _load_font(font_size)
        wrapped = "\n".join(
            _wrap_text_to_width(draw, clean_text(value), font, maximum_width)
        )
        bounds = draw.multiline_textbbox((0, 0), wrapped, font=font, spacing=3)
        if bounds[3] - bounds[1] <= maximum_height:
            return font
    return _load_font(minimum_size)


def _fit_body_text(draw, value, maximum_width, maximum_height):
    value = clean_text(value)
    for font_size in range(26, 15, -2):
        font = _load_font(font_size)
        spacing = max(6, round(font_size * 0.35))
        wrapped_text = "\n".join(_wrap_text_to_width(draw, value, font, maximum_width))
        bounds = draw.multiline_textbbox(
            (0, 0),
            wrapped_text,
            font=font,
            spacing=spacing,
        )
        if bounds[3] - bounds[1] <= maximum_height:
            return wrapped_text, font, spacing

    # Keep every word visible even for unusually long supplied scene text.
    font = _load_font(14)
    spacing = 5
    return "\n".join(_wrap_text_to_width(draw, value, font, maximum_width)), font, spacing


def _wrap_text_to_width(draw, value, font, maximum_width):
    words = value.split()
    if not words:
        return [""]

    lines = []
    current_line = words[0]
    for word in words[1:]:
        candidate = f"{current_line} {word}"
        bounds = draw.textbbox((0, 0), candidate, font=font)
        if bounds[2] - bounds[0] <= maximum_width:
            current_line = candidate
        else:
            lines.append(current_line)
            current_line = word
    lines.append(current_line)
    return lines


def _remove_expired_videos(output_directory, maximum_age_hours=720):
    cutoff = time.time() - maximum_age_hours * 60 * 60
    for video_path in output_directory.glob("*.mp4"):
        try:
            if video_path.stat().st_mtime < cutoff:
                video_path.unlink()
        except OSError:
            continue


def _shorten(value, maximum_length):
    value = clean_text(value)
    if len(value) <= maximum_length:
        return value
    return value[: maximum_length - 3].rstrip() + "..."


def _group_sentences(sentences, scene_count):
    groups = []
    sentence_count = len(sentences)
    for index in range(scene_count):
        start = round(index * sentence_count / scene_count)
        end = round((index + 1) * sentence_count / scene_count)
        groups.append(sentences[start:max(start + 1, end)])
    return groups


def _teaching_narration(sentences, word_budget):
    usable_sentences = [clean_text(sentence) for sentence in sentences if clean_text(sentence)]
    if not usable_sentences:
        return ""
    if len(usable_sentences) == 1:
        explanation = _narration_for_scene(usable_sentences, word_budget)
        return (
            "A useful way to understand this concept is to focus on the following "
            f"point. {explanation}"
        )

    main_budget = max(12, min(word_budget // 2, word_budget - 12))
    main_point = _narration_for_scene(usable_sentences[:1], main_budget)
    supporting_detail = _narration_for_scene(
        usable_sentences[1:],
        max(12, word_budget - len(main_point.split())),
    )
    return (
        f"The main point is this. {main_point} "
        f"The supporting explanation is as follows. {supporting_detail}"
    )


def _screen_text_for_scene(sentences):
    complete_sentences = [
        clean_text(sentence)
        for sentence in sentences
        if clean_text(sentence)
    ]
    if not complete_sentences:
        return "Follow the narrated explanation and the visual relationship."
    return " ".join(complete_sentences[:2])


def _topic_heading(sentences, index):
    first_sentence = clean_text(sentences[0]) if sentences else ""
    prefix = clean_text(first_sentence.split(":", 1)[0]) if ":" in first_sentence else ""
    if 1 <= len(prefix.split()) <= 8:
        return prefix

    keywords = _extract_visual_keywords(first_sentence, maximum=3)
    if not keywords:
        return f"Key Concept {index}"
    return " ".join(
        keyword if keyword.isupper() else keyword.capitalize()
        for keyword in keywords
    )


def _extract_visual_keywords(value, maximum=5):
    words = re.findall(r"[A-Za-z][A-Za-z0-9\-']{1,}", clean_text(value))
    candidates = [
        word
        for word in words
        if (
            word.casefold() not in VISUAL_STOP_WORDS
            and (len(word) >= 4 or word.isupper())
        )
    ]
    if not candidates:
        candidates = words

    counts = Counter(word.casefold() for word in candidates)
    first_positions = {}
    original_forms = {}
    for position, word in enumerate(candidates):
        key = word.casefold()
        first_positions.setdefault(key, position)
        original_forms.setdefault(key, word)

    ranked = sorted(
        counts,
        key=lambda key: (-counts[key], first_positions[key]),
    )
    return [
        original_forms[key] if original_forms[key].isupper()
        else original_forms[key].capitalize()
        for key in ranked[:maximum]
    ]


def _visual_keywords_for_scene(heading, sentences):
    content_keywords = _extract_visual_keywords(
        " ".join(sentences),
        maximum=6,
    )
    normalized_heading = clean_text(heading)
    generic_headings = {"lesson overview", "review and next steps"}
    if normalized_heading.casefold() in generic_headings:
        return content_keywords[:5]

    heading_words = {
        word.casefold()
        for word in re.findall(r"[A-Za-z][A-Za-z0-9\-']{1,}", normalized_heading)
    }
    supporting_keywords = [
        keyword
        for keyword in content_keywords
        if keyword.casefold() not in heading_words
    ]
    return [normalized_heading, *supporting_keywords][:5]


def _normalize_visual_keywords(raw_keywords, fallback_text):
    if isinstance(raw_keywords, list):
        keywords = [
            clean_text(keyword)
            for keyword in raw_keywords[:5]
            if clean_text(keyword)
        ]
        if keywords:
            return keywords
    return _extract_visual_keywords(fallback_text, maximum=5)


def _choose_visual_type(value):
    normalized = clean_text(value).casefold()
    if any(
        marker in normalized
        for marker in (
            "advantage", "disadvantage", "compare", "comparison",
            "difference", " versus ", "benefit", "limitation",
        )
    ):
        return "comparison"
    if any(
        marker in normalized
        for marker in (
            "process", "step", "stage", "cycle", "workflow", "first ",
            " then ", "finally", "input", "output",
        )
    ):
        return "process"
    if any(
        marker in normalized
        for marker in (
            "network", "cloud", "server", "client", "internet",
            "database", "distributed", "protocol", "computing",
        )
    ):
        return "network"
    if any(
        marker in normalized
        for marker in (
            "component", "layer", "architecture", "category",
            "structure", "hierarchy", "types of",
        )
    ):
        return "hierarchy"
    return "concept"


def _focus_text_on_subtopic(text, subtopic):
    sentences = split_sentences(text)
    if len(sentences) <= 3:
        return text

    topic_words = {
        word.lower()
        for word in re.findall(r"[A-Za-z][A-Za-z0-9\-']{2,}", subtopic)
    }
    normalized_subtopic = subtopic.casefold()
    scored_sentences = []
    for index, sentence in enumerate(sentences):
        normalized_sentence = sentence.casefold()
        score = sum(
            len(re.findall(rf"\b{re.escape(word)}\b", normalized_sentence))
            for word in topic_words
        )
        if normalized_subtopic in normalized_sentence:
            score += 5
        if score:
            scored_sentences.append((score, index))

    selected_indexes = set()
    for _, anchor_index in sorted(scored_sentences, reverse=True)[:6]:
        selected_indexes.update(
            range(max(0, anchor_index - 1), min(len(sentences), anchor_index + 2))
        )

    if not selected_indexes:
        # Some detected PDF headings are excluded from paragraph text. Give each
        # such heading a stable, distinct section of the document as a fallback.
        digest = hashlib.sha256(normalized_subtopic.encode("utf-8")).digest()
        window_size = min(12, len(sentences))
        maximum_start = len(sentences) - window_size
        start = int.from_bytes(digest[:4], "big") % (maximum_start + 1)
        selected_indexes.update(range(start, start + window_size))

    return " ".join(sentences[index] for index in sorted(selected_indexes))


def _narration_for_scene(sentences, word_budget):
    selected_words = []
    for sentence in sentences:
        sentence_words = sentence.strip().split()
        if not sentence_words:
            continue
        remaining = word_budget - len(selected_words)
        if remaining <= 0:
            break
        selected_words.extend(sentence_words[:remaining])
        if len(selected_words) >= word_budget:
            break

    narration = " ".join(selected_words).strip()
    if narration and narration[-1] not in ".!?":
        narration += "."
    return narration


def _bounded_int(value, default, minimum, maximum):
    try:
        parsed = int(value)
    except (TypeError, ValueError):
        parsed = default
    return max(minimum, min(parsed, maximum))
