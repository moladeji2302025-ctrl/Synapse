# Third-party components

Kept so licences and credits are not lost. Verify each before anything is submitted.

| Component | Used for | Licence | Notes |
|---|---|---|---|
| Piper 2023.11.14-2 (https://github.com/rhasspy/piper) | The PC agent's offline voice | MIT | Prebuilt Windows program fetched by `pc/tools/get-voice.ps1`, never committed. The repository is archived (development moved to a GPL-3 successor, not used). Bundles eSpeak NG (GPL-3.0), run as a separate program; confirm this is acceptable before submission. |
| Voice `en_US-ljspeech-medium` (https://huggingface.co/rhasspy/piper-voices) | The PC agent's offline voice | Public domain (LJ Speech dataset, https://keithito.com/LJ-Speech-Dataset/), as stated on the voice's model card | Not committed. Credit is kept in `voice\CREDITS.txt` beside it. |

Not used: the Imogen clone (personal use only, never in anything submitted), and voices from
voice-models.com (no licence information).
