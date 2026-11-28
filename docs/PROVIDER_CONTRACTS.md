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
- SpeechKit v3: recognizeFileAsync → сохранение remote ID → operations/{id} → getRecognition, разбор JSONL. Поддерживаемые контейнеры WAV PCM16, MP3, OGG/Opus. Документация v3 принимает либо `content` целиком (до 60 МБ в теле запроса), либо `uri` файла в Object Storage. Потоковой загрузки тела нет, поэтому файл в пределах общего потолка 24 МБ по-прежнему уходит целиком в `content`. URI бакета не используется: программа не кладёт запись клиента в Object Storage. M4A и FLAC перед отправкой преобразуются отдельным процессом FFmpeg в WAV рядом с оригиналом; WAV, OGG и MP3 не перекодируются.
- SpeechKit v1: сохранена поддержка короткого OGG/Opus.
- Deepgram: POST listen, русский язык, smart_format/diarize/utterances.
- AssemblyAI: upload → transcript → polling transcript/{id}. Remote ID сохраняется.
- Azure: multipart Fast transcription API.
- Google Cloud Speech v1: синхронный speech:recognize.
- SaluteSpeech, сверено с документацией от 5 марта 2026 (приём запросов открыт): короткий файл до 2 МБ и одной минуты по-прежнему идёт в синхронный `speech:recognize`. Более длинный файл: `POST /rest/v1/data:upload` (`request_file_id`) → `POST /rest/v1/speech:async_recognize` (`result.id`) → `GET /rest/v1/task:get?id=` → `GET /rest/v1/data:download?response_file_id=`. Загруженный файл и результат хранятся 72 часа. Оба идентификатора пишутся в `remoteId` вида `salute:{fileId}:{taskId}` до опроса. Протухший или неизвестный id не вызывает новую загрузку. Отмена в программе останавливает только местное ожидание: отдельный `task:cancel` не вызывается.
- Whisper/Parakeet локально требуют заранее работающего audio/transcriptions сервера.

Общий текущий предел файла — 24 МБ. Он не поднят. Перед копией в `Audio/` проверяется свободное место. Ограничения конкретного API могут быть меньше. Расширение файла не гарантирует кодек.

FFmpeg запускается отдельным процессом из очереди, не из интерфейса, и только если выбранный адаптер не принимает контейнер. Одновременно не больше одного процесса; отмена задачи и выход программы его завершают. Оригинал в `Audio/` не затирается, рядом пишется `*.prepared.wav`. Бинарник в `installer/` не добавлен: чужая сборка без прочитанной лицензии туда не кладётся. Программа ищет `ffmpeg.exe` рядом с собой или в PATH.

Поля задачи для напарника, карточку не менял: `segments` (массив `id`, `startSeconds`, `endSeconds`, `speaker`, `role`, `confidence`, `defect`) и `transfer` (`local`, `sent`, `waiting`, `downloaded`). Строка `transcript` и прежние поля анализа на месте. `defect` пустой, если адаптер не сообщил дефект. Дефектный интервал не ставит `conflict` и не переводит пункт в «не выполнено». `transfer=sent` при пустом идентификаторе шага — состояние «нужно решение», новый POST не отправляется.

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
