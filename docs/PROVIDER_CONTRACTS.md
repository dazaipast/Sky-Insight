# Контракты подключений

## Анализ

- OpenAI, Yandex AI Studio, GigaChat, Mistral, DeepSeek, Qwen, совместимый/локальный сервер: POST chat/completions.
- Claude: POST messages, x-api-key и anthropic-version.
- Gemini: POST models/{model}:generateContent, x-goog-api-key.
- GigaChat/SaluteSpeech: Authorization key → POST OAuth → временный bearer token.
- Анализ должен вернуть JSON с outcome и массивом checks. Цитаты checks.evidence проверяются на наличие в расшифровке; неподтверждённый ответ отклоняется.
- Список моделей: GET models с разбором data либо models. Наличие модели в каталоге не заменяет пробный запрос.

## Распознавание

- OpenAI/Voxtral/совместимый сервер: multipart POST audio/transcriptions. Для diarize запрашивается diarized_json, для whisper-1 — verbose_json.
- SpeechKit v3: recognizeFileAsync → сохранение remote ID → operations/{id} → getRecognition, разбор JSONL. Поддерживаемые контейнеры WAV PCM16, MP3, OGG/Opus.
- SpeechKit v1: сохранена поддержка короткого OGG/Opus.
- Deepgram: POST listen, русский язык, smart_format/diarize/utterances.
- AssemblyAI: upload → transcript → polling transcript/{id}. Remote ID сохраняется.
- Azure: multipart Fast transcription API.
- Google Cloud Speech v1: синхронный speech:recognize.
- SaluteSpeech: синхронный speech:recognize, до 2 МБ/одной минуты.
- Whisper/Parakeet локально требуют заранее работающего audio/transcriptions сервера.

Общий текущий предел файла — 24 МБ. Ограничения конкретного API могут быть меньше. Расширение файла не гарантирует правильный кодек. FFmpeg в поставку ещё не включён.

## Источники

- https://developers.openai.com/api/docs/guides/transcription
- https://platform.claude.com/docs/en/api/overview
- https://aistudio.google.com/api-reference/generate-content
- https://aistudio.yandex.ru/ru/docs/speechkit/stt-v3/api-ref/AsyncRecognizer/recognizeFile
- https://aistudio.yandex.ru/ru/docs/speechkit/stt-v3/api-ref/AsyncRecognizer/getRecognition
- https://developers.sber.ru/docs/ru/gigachat/api/reference/rest/post-token
- https://developers.deepgram.com/docs/pre-recorded-audio
- https://www.assemblyai.com/docs/pre-recorded-audio/api-reference/transcripts/submit
- https://learn.microsoft.com/en-us/azure/ai-services/speech-service/fast-transcription-create
- https://docs.cloud.google.com/speech-to-text/docs/reference/rest/v1/speech/recognize
