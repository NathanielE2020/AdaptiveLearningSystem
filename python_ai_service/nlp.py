
import json
import math
import os
import re
import urllib.error
import urllib.request
from collections import Counter

# Groq AI configuration
GROQ_API_URL = "https://api.groq.com/openai/v1/chat/completions"
GROQ_MODEL = os.getenv("GROQ_MODEL", "openai/gpt-oss-20b")
GROQ_API_KEY = os.getenv("GROQ_API_KEY", "").strip()
GROQ_TIMEOUT = 90


STOP_WORDS = {
    "a", "an", "and", "are", "as", "at", "be", "because", "been",
    "before", "being", "between", "both", "but", "by", "can", "could",
    "did", "do", "does", "doing", "during", "each", "for", "from",
    "further", "had", "has", "have", "having", "he", "her", "here",
    "hers", "him", "his", "how", "i", "if", "in", "into", "is", "it",
    "its", "itself", "just", "me", "more", "most", "my", "no", "nor",
    "not", "of", "off", "on", "once", "only", "or", "other", "our",
    "out", "over", "own", "same", "she", "should", "so", "some",
    "such", "than", "that", "the", "their", "them", "then", "there",
    "these", "they", "this", "those", "through", "to", "too", "under",
    "until", "up", "very", "was", "we", "were", "what", "when",
    "where", "which", "while", "who", "whom", "why", "will", "with",
    "would", "you", "your", "also", "after", "again", "against",
    "about", "above", "below", "between", "however", "therefore",
    "thus", "although", "though", "since", "without", "within",
    "using", "used", "use", "based", "according", "following",
    "including", "example", "examples", "figure", "figures", "table",
    "tables", "chapter", "section", "introduction", "conclusion",
    "content", "information", "material", "materials", "document",
    "documents", "page", "pages", "part", "parts", "topic", "topics",
    "subject", "subjects", "important", "various", "different",
    "many", "much", "several", "first", "second", "third", "new",
    "known", "called", "shown", "given", "make", "made", "way",
    "well", "one", "two", "three", "four", "five"
}


EXPLANATION_MARKERS = (
    "is defined as",
    "are defined as",
    "refers to",
    "is known as",
    "is the process",
    "is a process",
    "is the study",
    "is the method",
    "consists of",
    "is responsible for",
    "means that",
    "can be described as",
    "is used to",
    "are used to",
)

def call_groq(prompt, system_message=None):
    """
    Send a prompt to Groq and return the generated text.
    Returns None if the API is unavailable or the response is invalid.
    """

    if not GROQ_API_KEY:
        return None

    payload = {
        "model": GROQ_MODEL,
        "messages": [
            {
                "role": "system",
                "content": system_message or (
                    "You are an expert academic assessment designer. "
                    "Generate accurate, clear and grammatically correct "
                    "questions based strictly on the supplied study material."
                )
            },
            {
                "role": "user",
                "content": prompt
            }
        ],
        "reasoning_effort": "low",
        "max_completion_tokens": 6000,
        "response_format": {
            "type": "json_object"
        }
    }

    request = urllib.request.Request(
        GROQ_API_URL,
        data=json.dumps(payload).encode("utf-8"),
        headers={
            "Authorization": f"Bearer {GROQ_API_KEY}",
            "Content-Type": "application/json",
            "User-Agent": "AdaptiveLearningSystem/1.0"
        },
        method="POST"
    )

    try:
        with urllib.request.urlopen(
            request,
            timeout=GROQ_TIMEOUT
        ) as response:
            result = json.loads(
                response.read().decode("utf-8")
            )

        content = (
            result.get("choices", [{}])[0]
            .get("message", {})
            .get("content")
        )

        if not content:
            return None

        return content

    except (
        urllib.error.HTTPError,
        urllib.error.URLError,
        TimeoutError,
        json.JSONDecodeError,
        KeyError,
        IndexError,
        TypeError,
    ) as error:
        print(f"Groq API error: {error}")
        return None

    except Exception as error:
        print(f"Unexpected Groq error: {error}")
        return None


def determine_difficulty(score=None, requested=None):
    numeric_score = parse_score(score)

    if numeric_score is not None:
        if numeric_score < 50:
            return "Easy"
        if numeric_score <= 80:
            return "Medium"
        return "Hard"

    requested_value = normalize_difficulty(requested)
    return requested_value or "Medium"


def parse_score(score):
    if score is None or score == "":
        return None

    try:
        parsed = float(str(score).strip().replace("%", ""))
        return parsed if math.isfinite(parsed) else None
    except (ValueError, TypeError):
        return None


def normalize_difficulty(value):
    value = (value or "").strip().lower()

    if value == "easy":
        return "Easy"
    if value == "medium":
        return "Medium"
    if value == "hard":
        return "Hard"

    return None

def validate_ai_questions(
    questions,
    mcq_count,
    true_false_count,
    short_answer_count,
    source_text,
):
    """
    Validate question types, counts, options and answers.
    Reject the entire AI response if it does not meet requirements.
    """

    expected_counts = {
        "MCQ": max(0, int(mcq_count)),
        "TrueFalse": max(0, int(true_false_count)),
        "ShortAnswer": max(0, int(short_answer_count)),
    }

    actual_counts = {
        "MCQ": 0,
        "TrueFalse": 0,
        "ShortAnswer": 0,
    }

    validated = []
    seen_questions = set()
    source_tokens = set(tokenize(source_text))
    generic_question_words = {
        "question", "statement", "study", "material", "following",
        "term", "concept", "correctly", "completes", "described",
        "describes", "identify", "select", "based", "best", "below",
        "choose", "accurately", "information", "idea", "determine",
        "according", "main", "primarily", "explain", "evaluate",
        "true", "false",
    }

    def evidence_fraction(value):
        terms = [
            term for term in tokenize(value)
            if term not in generic_question_words
        ]
        if not terms:
            return 0.0
        return sum(term in source_tokens for term in terms) / len(terms)

    if not isinstance(questions, list):
        return None

    for item in questions:
        if not isinstance(item, dict):
            return None

        question_type = item.get("type")
        question = clean_text(item.get("question", ""))
        correct_answer = clean_text(item.get("correctAnswer", ""))
        topic = clean_text(item.get("topic", ""))

        if question_type not in expected_counts:
            return None

        if not question or not correct_answer or not topic:
            return None

        if evidence_fraction(topic) < 0.5 or evidence_fraction(question) < 0.4:
            return None

        question_key = re.sub(
            r"[^a-z0-9]+",
            " ",
            question.lower()
        ).strip()

        if question_key in seen_questions:
            return None

        seen_questions.add(question_key)

        options = item.get("options", [])

        if not isinstance(options, list):
            return None

        options = [
            clean_text(option)
            for option in options
            if isinstance(option, str) and clean_text(option)
        ]

        if question_type == "MCQ":
            if len(options) != 4:
                return None

            if len({option.lower() for option in options}) != 4:
                return None

            if sum(
                option.lower() == correct_answer.lower()
                for option in options
            ) != 1:
                return None

            if evidence_fraction(correct_answer) < 0.5 or any(
                evidence_fraction(option) < 0.5
                for option in options
            ):
                return None

        elif question_type == "TrueFalse":
            if [option.lower() for option in options] != [
                "true", "false"
            ]:
                return None

            if correct_answer.lower() not in ("true", "false"):
                return None

            correct_answer = correct_answer.capitalize()

            statement = re.sub(
                r"^\s*true\s+or\s+false\s*\??\s*[:\-]?\s*",
                "",
                question,
                flags=re.IGNORECASE,
            )
            if evidence_fraction(statement) < 0.5:
                return None

        elif question_type == "ShortAnswer":
            if options:
                return None
            if evidence_fraction(correct_answer) < 0.5:
                return None

        actual_counts[question_type] += 1

        validated.append({
            "type": question_type,
            "question": question,
            "options": options,
            "correctAnswer": correct_answer,
            "topic": topic,
        })

    if actual_counts != expected_counts:
        print(
            "AI quiz count mismatch:",
            actual_counts,
            "Expected:",
            expected_counts,
        )
        return None

    return validated

def generate_ai_quiz(
    text,
    title,
    difficulty,
    mcq_count,
    true_false_count,
    short_answer_count,
):
    """
    Generate source-grounded academic questions using Groq.
    Returns a quiz dictionary or None if generation fails.
    """

    if not GROQ_API_KEY or not clean_text(text):
        return None

    requested_total = (
        max(0, int(mcq_count))
        + max(0, int(true_false_count))
        + max(0, int(short_answer_count))
    )

    if requested_total == 0:
        return None

    # Keep the prompt within a reasonable free-tier token budget.
    source_text = clean_text(text)[:18000]

    prompt = f"""
Create an academic quiz using ONLY the supplied study material.

QUIZ DETAILS
Title: {title or "Generated Quiz"}
Difficulty: {difficulty}

REQUIRED QUESTION COUNTS
Multiple-choice questions (MCQ): {max(0, int(mcq_count))}
True/False questions: {max(0, int(true_false_count))}
Short-answer questions: {max(0, int(short_answer_count))}
Total questions: {requested_total}

QUESTION QUALITY REQUIREMENTS

1. Every question must be grammatically correct, clear and meaningful.
2. Test actual academic concepts, not random frequent words.
3. Preserve complete technical terms, including multi-word concepts.
   Examples: Central Processing Unit, Random Access Memory,
   Computer Architecture and Cache Memory.
4. Questions and answers must be supported by the supplied material.
5. Do not invent facts or require outside knowledge.
6. Avoid repeated questions and repeated concepts where possible.
7. Match the requested difficulty level.

MCQ REQUIREMENTS
- Each MCQ must have exactly four distinct options.
- Options must be plausible and belong to the same conceptual category.
- Exactly one option must be correct.
- The correctAnswer must exactly match one option.
- Do not use vague distractors such as Definition, Process or Conclusion.

TRUE/FALSE REQUIREMENTS
- Each question must contain one complete factual statement.
- Use only True or False as correctAnswer.
- False statements must be meaningfully incorrect, not created by
  randomly replacing a word inside a technical term.

SHORT-ANSWER REQUIREMENTS
- Ask a clear question that can be answered briefly.
- options must be an empty array [].
- correctAnswer must contain the expected concise answer.

OUTPUT FORMAT

Return ONLY a valid JSON object with this structure:

{{
  "questions": [
    {{
      "type": "MCQ",
      "question": "Question text",
      "options": ["Option A", "Option B", "Option C", "Option D"],
      "correctAnswer": "Option A",
      "topic": "Academic concept"
    }},
    {{
      "type": "TrueFalse",
      "question": "True or False? Statement",
      "options": ["True", "False"],
      "correctAnswer": "True",
      "topic": "Academic concept"
    }},
    {{
      "type": "ShortAnswer",
      "question": "Question text",
      "options": [],
      "correctAnswer": "Expected answer",
      "topic": "Academic concept"
    }}
  ]
}}

Generate exactly the requested number of each question type.
Do not include Markdown code fences or explanations.

STUDY MATERIAL:
{source_text}
"""

    try:
        response_text = call_groq(prompt)

        if not response_text:
            return None

        result = json.loads(response_text)

        if not isinstance(result, dict):
            return None

        questions = result.get("questions")

        if not isinstance(questions, list):
            return None

        validated_questions = validate_ai_questions(
            questions,
            mcq_count,
            true_false_count,
            short_answer_count,
            text,
        )

        if validated_questions is None:
            return None

        return {
            "success": True,
            "quizTitle": title or "Generated Quiz",
            "difficulty": difficulty,
            "summary": summarize_text(text, sentence_count=3),
            "generationMethod": "groq",
            "questions": validated_questions,
        }

    except (
        json.JSONDecodeError,
        TypeError,
        ValueError,
        KeyError,
    ) as error:
        print(f"AI quiz parsing error: {error}")
        return None


def generate_quiz_from_text(
    text,
    title,
    difficulty="Medium",
    mcq_count=5,
    true_false_count=3,
    short_answer_count=3,
):
    cleaned_text = clean_text(text)
    sentences = split_sentences(cleaned_text)

    if not cleaned_text:
        return {
            "success": False,
            "message": "The source material contains no readable text.",
            "quizTitle": title or "Generated Quiz",
            "difficulty": difficulty,
            "summary": "",
            "generationMethod": "none",
            "questions": [],
        }

        # Try AI-powered quiz generation first.
    ai_result = generate_ai_quiz(
        text=cleaned_text,
        title=title,
        difficulty=difficulty,
        mcq_count=mcq_count,
        true_false_count=true_false_count,
        short_answer_count=short_answer_count,
    )

    if ai_result is not None:
        print("Quiz generated successfully using Groq AI.")
        return ai_result

    print("Groq AI unavailable or response invalid. Using rule-based fallback.")

    if not sentences:
        sentences = [cleaned_text[:500]]

    total_questions = (
        max(0, mcq_count)
        + max(0, true_false_count)
        + max(0, short_answer_count)
    )

    keywords = extract_keywords(
        cleaned_text,
        limit=max(30, total_questions * 5),
    )

    if not keywords:
        return {
            "success": False,
            "message": "The source material does not contain enough clear concepts to build questions.",
            "quizTitle": title or "Generated Quiz",
            "difficulty": difficulty,
            "summary": summarize_text(cleaned_text, sentence_count=3),
            "generationMethod": "none",
            "questions": [],
        }

    questions = []
    used_concepts = set()

    def next_concept(position):
        # Prefer concepts that have not already been tested.
        for keyword in keywords:
            if keyword.lower() not in used_concepts:
                used_concepts.add(keyword.lower())
                return keyword

        # Reuse concepts only when the source contains too few
        # distinct candidates for the requested number of questions.
        return keywords[position % len(keywords)]

    # Multiple-choice questions
    for index in range(max(0, mcq_count)):
        keyword = next_concept(index)
        sentence = find_sentence_with_keyword(sentences, keyword)

        if not sentence:
            sentence = sentences[index % len(sentences)]

        questions.append(
            make_mcq_question(
                sentence,
                keyword,
                keywords,
                difficulty,
                index,
            )
        )

    # True/False questions
    for index in range(max(0, true_false_count)):
        position = max(0, mcq_count) + index
        keyword = next_concept(position)
        sentence = find_sentence_with_keyword(sentences, keyword)

        if not sentence:
            sentence = sentences[position % len(sentences)]

        questions.append(
            make_true_false_question(
                sentence,
                keyword,
                keywords,
                difficulty,
                index,
            )
        )

    # Short-answer questions
    for index in range(max(0, short_answer_count)):
        position = (
            max(0, mcq_count)
            + max(0, true_false_count)
            + index
        )

        keyword = next_concept(position)
        sentence = find_sentence_with_keyword(sentences, keyword)

        if not sentence:
            sentence = sentences[position % len(sentences)]

        questions.append(
            make_short_answer_question(
                sentence,
                keyword,
                difficulty,
            )
        )

    if len(questions) != total_questions or any(
        question["type"] == "MCQ" and len(question["options"]) != 4
        for question in questions
    ):
        return {
            "success": False,
            "message": "The source material does not support enough distinct, source-based questions.",
            "quizTitle": title or "Generated Quiz",
            "difficulty": difficulty,
            "summary": summarize_text(cleaned_text, sentence_count=3),
            "generationMethod": "none",
            "questions": [],
        }

    return {
        "success": True,
        "quizTitle": title or "Generated Quiz",
        "difficulty": difficulty,
        "summary": summarize_text(cleaned_text, sentence_count=3),
        "generationMethod": "rule-based",
        "questions": questions,
    }


def summarize_text(text, sentence_count=3):
    cleaned_text = clean_text(text)
    sentences = split_sentences(cleaned_text)

    if not sentences:
        return cleaned_text[:500]

    sentence_count = max(1, min(sentence_count, len(sentences)))
    keywords = extract_keywords(cleaned_text, limit=30)
    keyword_weights = Counter(keywords)

    scored = []

    for position, sentence in enumerate(sentences):
        tokens = tokenize(sentence)

        if not tokens:
            continue

        score = sum(
            keyword_weights[token] + 1
            for token in tokens
            if token in keyword_weights
        )

        score /= max(len(tokens), 1)

        # Prefer sentences that contain explanatory language.
        if contains_explanation_marker(sentence):
            score *= 1.2

        scored.append((score, position, sentence))

    if not scored:
        return " ".join(sentences[:sentence_count])

    selected = sorted(
        sorted(scored, key=lambda item: item[0], reverse=True)[:sentence_count],
        key=lambda item: item[1],
    )

    return " ".join(item[2] for item in selected)


def make_mcq_question(sentence, keyword, keywords, difficulty, index):
    correct_answer = display_term(keyword)
    blanked_sentence = blank_keyword(sentence, keyword)

    if difficulty == "Easy":
        question_text = (
            "Which term correctly completes the statement below?\n"
            f"{blanked_sentence}"
        )
    elif difficulty == "Hard":
        question_text = (
            "Select the concept that most accurately completes this "
            "statement from the study material:\n"
            f"{blanked_sentence}"
        )
    else:
        question_text = (
            "Which term best completes the following statement?\n"
            f"{blanked_sentence}"
        )

    return {
        "type": "MCQ",
        "question": question_text,
        "options": build_options(correct_answer, keywords, index),
        "correctAnswer": correct_answer,
        "topic": correct_answer,
    }


def make_short_answer_question(sentence, keyword, difficulty):
    correct_answer = display_term(keyword)
    clue = sentence_preview(sentence, keyword)

    if difficulty == "Easy":
        question_text = (
            "Identify the term described in the following statement:\n"
            f"{clue}"
        )
    elif difficulty == "Hard":
        question_text = (
            "Which concept is most directly represented by the "
            "following information?\n"
            f"{clue}"
        )
    else:
        question_text = (
            "What term is being described in the following statement?\n"
            f"{clue}"
        )

    return {
        "type": "ShortAnswer",
        "question": question_text,
        "options": [],
        "correctAnswer": correct_answer,
        "topic": correct_answer,
    }


def make_true_false_question(sentence, keyword, keywords, difficulty, index):
    correct_topic = display_term(keyword)

    if index % 2 == 0:
        statement = clean_text(sentence)
        correct_answer = "True"
    else:
        distractors = [
            item for item in keywords
            if item.lower() != keyword.lower()
            and item.lower() not in tokenize(sentence)
        ]

        if not distractors:
            distractors = [
                item for item in keywords
                if item.lower() != keyword.lower()
            ]

        if distractors:
            distractor = distractors[index % len(distractors)]
            pattern = re.compile(
                rf"\b{re.escape(keyword)}\b",
                re.IGNORECASE,
            )

            statement = pattern.sub(
                display_term(distractor),
                sentence,
                count=1,
            )

            # If replacement was not possible, use the original
            # statement instead of creating an unreliable false claim.
            if statement == sentence:
                statement = clean_text(sentence)
                correct_answer = "True"
            else:
                correct_answer = "False"
        else:
            statement = clean_text(sentence)
            correct_answer = "True"

    if difficulty == "Hard":
        question_text = (
            "Evaluate the following statement based on the study "
            f"material. True or False?\n{statement}"
        )
    else:
        question_text = (
            f"True or False?\n{statement}"
        )

    return {
        "type": "TrueFalse",
        "question": question_text,
        "options": ["True", "False"],
        "correctAnswer": correct_answer,
        "topic": correct_topic,
    }


def build_options(correct_answer, keywords, index):
    options = [correct_answer]

    for keyword in keywords:
        if len(options) >= 4:
            break

        option = display_term(keyword)

        if option.lower() != correct_answer.lower() and all(
            option.lower() != existing.lower()
            for existing in options
        ):
            options.append(option)

    # Rotate the options so the correct answer is not always first.
    if len(options) < 4:
        return options

    rotation = index % len(options)

    return options[rotation:] + options[:rotation]


def extract_keywords(text, limit=20):
    tokens = tokenize(text)

    if not tokens:
        return []

    frequencies = Counter(tokens)
    sentences = split_sentences(clean_text(text))

    # Count how widely each candidate appears across the document.
    sentence_presence = Counter()

    for sentence in sentences:
        sentence_presence.update(set(tokenize(sentence)))

    scored = []

    for word, frequency in frequencies.items():
        if word in STOP_WORDS or len(word) < 4:
            continue

        # Give a modest preference to specific terms and words
        # that appear in multiple sentences.
        specificity = 1 + min(len(word), 12) / 30
        distribution = 1 + min(sentence_presence[word], 4) * 0.15

        score = frequency * specificity * distribution

        scored.append((word, score))

    scored.sort(key=lambda item: item[1], reverse=True)

    return [word for word, _ in scored[:max(0, limit)]]


def tokenize(text):
    return [
        token
        for token in re.findall(
            r"[A-Za-z][A-Za-z\-']{2,}",
            (text or "").lower(),
        )
        if token not in STOP_WORDS
    ]


def split_sentences(text):
    parts = re.split(r"(?<=[.!?])\s+", text or "")

    return [
        part.strip()
        for part in parts
        if len(part.strip()) > 20
    ]


def clean_text(text):
    return re.sub(r"\s+", " ", text or "").strip()


def find_sentence_with_keyword(sentences, keyword):
    pattern = re.compile(
        rf"\b{re.escape(keyword)}\b",
        re.IGNORECASE,
    )

    matches = [
        sentence
        for sentence in sentences
        if pattern.search(sentence)
    ]

    if not matches:
        return None

    # Prefer a sentence that explains something, rather than
    # an isolated mention of the selected word.
    def sentence_score(sentence):
        score = 0

        if contains_explanation_marker(sentence):
            score += 5

        word_count = len(tokenize(sentence))

        if 6 <= word_count <= 35:
            score += 2

        if sentence.count(",") > 3:
            score -= 1

        return score

    return max(matches, key=sentence_score)


def contains_explanation_marker(sentence):
    lower_sentence = sentence.lower()

    return any(
        marker in lower_sentence
        for marker in EXPLANATION_MARKERS
    )


def blank_keyword(sentence, keyword):
    pattern = re.compile(
        rf"\b{re.escape(keyword)}\b",
        re.IGNORECASE,
    )

    blanked = pattern.sub("________", sentence, count=1)

    return sentence_preview(blanked, keyword)


def sentence_preview(sentence, keyword=None, max_length=220):
    sentence = clean_text(sentence)

    if len(sentence) <= max_length:
        return sentence

    start = 0

    if keyword:
        keyword_index = sentence.lower().find(keyword.lower())

        if keyword_index >= 0:
            start = max(0, keyword_index - max_length // 2)

    end = min(len(sentence), start + max_length)
    preview = sentence[start:end].strip()

    if start > 0:
        preview = "..." + preview

    if end < len(sentence):
        preview += "..."

    return preview


def display_term(value):
    return " ".join(
        part.capitalize()
        for part in value.replace("-", " ").split()
    )
