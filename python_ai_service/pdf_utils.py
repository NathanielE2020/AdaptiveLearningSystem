import re
from collections import Counter
from io import BytesIO


def extract_text_from_pdf(pdf_bytes):
    errors = []

    try:
        return _extract_with_pymupdf(pdf_bytes)
    except Exception as exc:
        errors.append(f"PyMuPDF: {exc}")

    try:
        return _extract_with_pdfplumber(pdf_bytes)
    except Exception as exc:
        errors.append(f"pdfplumber: {exc}")

    raise RuntimeError(
        "Unable to extract PDF text. Install PyMuPDF or pdfplumber and upload a valid text-based PDF. "
        + " | ".join(errors)
    )


def _extract_with_pymupdf(pdf_bytes):
    import fitz

    page_records = []
    font_weights = Counter()

    with fitz.open(stream=pdf_bytes, filetype="pdf") as document:
        for page_number, page in enumerate(document, start=1):
            page_data = page.get_text("dict", sort=True)
            blocks = []

            for block in page_data.get("blocks", []):
                if block.get("type") != 0 or "lines" not in block:
                    continue

                lines = []
                for line in block.get("lines", []):
                    spans = []
                    for span in line.get("spans", []):
                        text = _clean_text(span.get("text", ""))
                        if not text:
                            continue

                        size = round(float(span.get("size", 0)), 1)
                        flags = int(span.get("flags", 0))
                        font_weights[size] += max(len(text), 1)
                        spans.append({"text": text, "size": size, "flags": flags})

                    line_text = _clean_text(" ".join(span["text"] for span in spans))
                    if line_text:
                        lines.append({"text": line_text, "spans": spans})

                block_text = _clean_text(" ".join(line["text"] for line in lines))
                if block_text:
                    blocks.append({"text": block_text, "lines": lines})

            page_records.append({"page": page_number, "blocks": blocks})

    body_font_size = _weighted_body_font_size(font_weights)
    headings = _detect_headings(page_records, body_font_size)
    heading_text = {heading["text"].casefold() for heading in headings}
    paragraphs = [
        {"page": page["page"], "text": block["text"]}
        for page in page_records
        for block in page["blocks"]
        if block["text"]
        and _normalize_section_title(block["text"]).casefold() not in heading_text
    ]
    text = "\n\n".join(paragraph["text"] for paragraph in paragraphs)

    return {
        "text": text,
        "page_count": len(page_records),
        "headings": headings,
        "paragraphs": paragraphs,
        "topics": _extract_topics(text, headings),
        "engine": "PyMuPDF",
    }


def _extract_with_pdfplumber(pdf_bytes):
    import pdfplumber

    paragraphs = []
    with pdfplumber.open(BytesIO(pdf_bytes)) as pdf:
        for page_number, page in enumerate(pdf.pages, start=1):
            page_text = page.extract_text() or ""
            for paragraph in re.split(r"\n\s*\n", page_text):
                cleaned = _clean_text(paragraph)
                if cleaned:
                    paragraphs.append({"page": page_number, "text": cleaned})

        page_count = len(pdf.pages)

    text = "\n\n".join(paragraph["text"] for paragraph in paragraphs)
    headings = _detect_fallback_headings(paragraphs)
    return {
        "text": text,
        "page_count": page_count,
        "headings": headings,
        "paragraphs": paragraphs,
        "topics": _extract_topics(text, headings),
        "engine": "pdfplumber-fallback",
    }


def _weighted_body_font_size(font_weights):
    if not font_weights:
        return 11.0
    return max(font_weights.items(), key=lambda item: item[1])[0]


def _detect_headings(page_records, body_font_size):
    headings = []
    seen = set()

    for page in page_records:
        for block in page["blocks"]:
            for line in block["lines"]:
                text = line["text"].strip()
                if not _is_heading_candidate(text):
                    continue

                largest_size = max((span["size"] for span in line["spans"]), default=0)
                is_bold = any(span["flags"] & 16 for span in line["spans"])
                is_uppercase = len(text) > 2 and text.upper() == text and any(char.isalpha() for char in text)
                is_larger_than_body = largest_size >= body_font_size + 1.0
                is_short_emphasized_heading = (
                    len(text.split()) <= 8 and (is_bold or is_uppercase)
                )
                if not is_larger_than_body and not is_short_emphasized_heading:
                    continue

                cleaned_title = _normalize_section_title(text)
                if not cleaned_title:
                    continue

                normalized = cleaned_title.casefold()
                if normalized in seen:
                    continue
                seen.add(normalized)

                headings.append(
                    {
                        "text": cleaned_title,
                        "page": page["page"],
                        "level": _heading_level(largest_size, body_font_size),
                    }
                )

    return headings[:50]


def _detect_fallback_headings(paragraphs):
    headings = []
    for paragraph in paragraphs:
        text = paragraph["text"]
        if _is_heading_candidate(text) and text.upper() == text:
            cleaned_title = _normalize_section_title(text)
            if cleaned_title:
                headings.append(
                    {"text": cleaned_title, "page": paragraph["page"], "level": 2}
                )
    return headings[:50]


def _is_heading_candidate(text):
    cleaned = _clean_text(text)
    return (
        4 <= len(cleaned) <= 96
        and len(cleaned.split()) <= 12
        and sum(character.isalpha() for character in cleaned) >= 3
        and sum(character in ",;•" for character in cleaned) <= 1
        and not cleaned.endswith((".", ",", ";", "?", "!"))
        and "://" not in cleaned
        and "@" not in cleaned
        and not re.fullmatch(r"(?:page\s*)?\d+", cleaned, flags=re.IGNORECASE)
    )


def _heading_level(font_size, body_font_size):
    if font_size >= body_font_size * 1.8:
        return 1
    if font_size >= body_font_size * 1.3:
        return 2
    return 3


def _extract_topics(text, headings, maximum_topics=12):
    topics = []
    seen = set()

    for heading in headings:
        value = _normalize_section_title(heading["text"])
        if not value or value.casefold() in seen:
            continue
        seen.add(value.casefold())
        topics.append(value)
        if len(topics) == maximum_topics:
            break

    return topics


def _normalize_section_title(value):
    title = _clean_text(value).strip("•·-–—:| ")
    title = re.sub(
        r"^(?:(?:chapter|section|unit|module|lesson)\s+)?"
        r"(?:\d+(?:\.\d+)*|[IVXLCDM]+)\s*[.:\-–—)]*\s+",
        "",
        title,
        flags=re.IGNORECASE,
    )
    title = re.sub(r"\s+\d{1,4}$", "", title).strip()
    return title if _is_clean_section_title(title) else ""


def _is_clean_section_title(title):
    words = title.split()
    sentence_style_words = sum(
        bool(word) and word[0].islower()
        for word in words
    )
    return (
        4 <= len(title) <= 90
        and len(words) <= 12
        and sum(character.isalpha() for character in title) >= 3
        and sum(character in ",;•" for character in title) <= 1
        and not (len(words) >= 7 and sentence_style_words >= 4)
        and not title.endswith((".", "?", "!"))
        and "://" not in title
        and "@" not in title
        and not re.fullmatch(r"(?:page\s*)?\d+", title, flags=re.IGNORECASE)
    )


def _clean_text(value):
    return re.sub(r"\s+", " ", str(value or "")).strip()
