FROM python:3.11-slim

ENV PYTHONUNBUFFERED=1
ENV PYTHONDONTWRITEBYTECODE=1
ENV PORT=10000
ENV IMAGEIO_FFMPEG_EXE=/usr/bin/ffmpeg
ENV ADAPTIVE_DATA_DIR=/tmp/adaptivelearning_data

WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends \
    ffmpeg \
    gcc \
    g++ \
    && rm -rf /var/lib/apt/lists/*

COPY requirements.txt .

RUN pip install --no-cache-dir --upgrade pip \
    && pip install --no-cache-dir -r requirements.txt

COPY . .

RUN mkdir -p /tmp/adaptivelearning_data/video_jobs \
    /tmp/adaptivelearning_data/generated_videos

EXPOSE 10000

CMD ["gunicorn", "--bind", "0.0.0.0:10000", "--workers", "1", "--threads", "4", "--timeout", "1800", "--graceful-timeout", "30", "--keep-alive", "5", "app:app"]
