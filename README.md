<div align="center">

<img src="assets/icon.png" width="128" height="128" alt="ViralForge">

# ViralForge

**Довге відео → вірусні шортси.**<br>
Подкасти, інтерв’ю, стріми й прямі ефіри — у готові Shorts, Reels і TikTok<br>
з кадром за мовцем, караоке-субтитрами, музикою й гачком. Сам публікує на YouTube у найкращий час.<br>
Одна програма замість AutoShorts, ViralCut 1.6, ViralCut Shorts і ViralCut2 — без кредитів, водяних знаків і хмари.

[![Build](https://img.shields.io/github/actions/workflow/status/Dimonchikk/ViralForge/build.yml?label=Build&logo=github)](https://github.com/Dimonchikk/ViralForge/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/Dimonchikk/ViralForge?label=Release&color=ff7a59)](https://github.com/Dimonchikk/ViralForge/releases/latest)
[![License](https://img.shields.io/badge/License-MIT-22c55e)](LICENSE)
[![Downloads](https://img.shields.io/github/downloads/Dimonchikk/ViralForge/total?label=Завантажень&color=22c55e)](https://github.com/Dimonchikk/ViralForge/releases)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D4?logo=windows&logoColor=white)](#встановлення)
[![C#](https://img.shields.io/badge/C%23-.NET%20Framework%204-6d28d9?logo=dotnet&logoColor=white)](#збірка)
[![Whisper](https://img.shields.io/badge/Whisper-локально-0ea5e9)](#можливості)

### [⬇️ Завантажити останній реліз](https://github.com/Dimonchikk/ViralForge/releases/latest) · [Встановлення](#встановлення) · [Можливості](#можливості) · [Збірка](#збірка) · [Сайт](https://dimonchikk.github.io/ViralForge/)

---

<img src="assets/screenshots/clips.png" width="860" alt="Кліпи з оцінкою віральності">

</div>

---

## Знімки екрана

<table>
<tr>
<td width="50%"><img src="assets/screenshots/home.png" alt="Головна"><br><b>Головна</b> — посилання або файл, проєкти, навантаження комп’ютера</td>
<td width="50%"><img src="assets/screenshots/create.png" alt="Новий проєкт"><br><b>Новий проєкт</b> — відрізок, до 200 кліпів, 8 форматів, ШІ-режим</td>
</tr>
<tr>
<td><img src="assets/screenshots/assistant.png" alt="Помічник"><br><b>Помічник</b> — чат, який сам нарізає, змінює рецепт і виправляє кліпи</td>
<td><img src="assets/screenshots/stats.png" alt="Статистика"><br><b>Статистика</b> — теплова карта «день × година» і поради</td>
</tr>
<tr>
<td><img src="assets/screenshots/calendar.png" alt="Календар"><br><b>Календар</b> — усі відео каналів, заплановані й опубліковані</td>
<td><img src="assets/screenshots/settings.png" alt="Налаштування"><br><b>Налаштування</b> — Google, Whisper, якість, кодування, потужність</td>
</tr>
</table>

## Можливості

**Звідки**
- YouTube, Twitch, TikTok, Instagram, VK, X — усе, що вміє yt-dlp; якість 1080 / 720 / 480.
- Своє відео будь-якого розміру, хоч 100 ГБ: читається на місці, без копії.
- Прямі ефіри: запис трансляції й кліпи по ходу.
- Економний режим для довгих відео: качається лише звук і потрібні шматки.

**Пошук моментів**
- Графік YouTube «найчастіше переглядають», сплески гучності, щільність мови, **сміх і оплески**.
- Межі на кінцях речень, без «ну, так от»; пропуск реклами; оцінка віральності 0–100 і «чому обрано».
- **ШІ-режим**: опишіть своїми словами, що шукати, — модель обере моменти.
- До **200 кліпів** з одного відео або «Додати кліп» вручну.

**Кадр і монтаж**
- **8 форматів**: 9:16, 4:5, 1:1, 3:4, 2:3, 4:3, 16:9, 21:9.
- Кадр за мовцем, розмитий фон, «Стрім» (камера зверху), **Split 50/50** і **картинка в картинці** з другим відео.
- Ручний зсув і наближення кожного кліпу, вирізання пауз, швидкість 0.8–1.5×, автонаближення, переходи.
- **Фонова музика**: 5 вбудованих треків або свій файл, автоприглушення під голос; чистий звук −14 LUFS.
- Логотип з розміром і положенням; обкладинка з найяскравішого кадру.

**Субтитри**
- **Whisper на вашому комп’ютері** (процесор або відеокарта через Vulkan) — без ключів; або автосубтитри YouTube, переклад, свій `.srt`.
- По 2–4 слова з підсвіткою, 6 стилів із караоке-заливкою, 29 шрифтів з кирилицею + свої TTF/OTF.
- Положення й розмір, гачок-заголовок, ручна правка тексту, SRT поруч із кліпом.

**Публікація й помічник**
- Кілька YouTube-каналів через «Увійти через Google», найкращий час за вашими переглядами, черга після денного ліміту.
- Календар, статистика, теплова карта й поради.
- **ШІ-помічник**: працює без моделі (вбудовані правила), з Ollama / LM Studio локально або за ключем.
- ZIP проєкту з відео, обкладинками, SRT і підписами.
- Кодування на відеокарті (NVIDIA / AMD / Intel) з тестом швидкості, потужність 25–100 %.

## Встановлення

1. Завантажте **`ViralForge-Setup.exe`** з [останнього релізу](https://github.com/Dimonchikk/ViralForge/releases/latest) — ярлики на робочому столі й у «Пуск», права адміністратора не потрібні.<br>Або портативну версію **`ViralForge.exe`**.
2. Якщо Windows попереджає про невідомого видавця: «Докладніше» → «Усе одно запустити».
3. При першому запуску програма сама завантажить FFmpeg і yt-dlp, а Whisper — коли вперше знадобиться.
4. «Канали» → **Увійти через Google** — і можна публікувати.

Потрібно: Windows 10 або 11 (x64). Оновлення програма перевіряє сама.

## Як це працює

1. **yt-dlp** завантажує відео (або лише звук у економному режимі) і субтитри; **Whisper** розпізнає мову, якщо субтитрів немає.
2. Моменти шукаються за переглядами, гучністю, мовою, сміхом і оплесками — або моделлю за вашим описом.
3. **FFmpeg** кадрує під формат, складає Split / PiP, вирізає паузи, міксує музику, накладає субтитри й гачок.
4. Назва, опис і теги — за шаблонами; публікація через YouTube Data API у найкращий час.

## Збірка

```powershell
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

Вбудований у Windows компілятор C# (.NET Framework 4.x), результат — `dist\ViralForge.exe`. Інсталятор — Inno Setup з `src\installer.iss`. Whisper збирається окремим workflow **Whisper binaries** і лежить у службовому релізі `whisper-bin`.

## Реліз

Версія — у `src/Version.cs`, опис змін — у [`CHANGES.md`](CHANGES.md) (розділ `## <версія>`). Workflow **Build** з потрібною версією збирає exe та інсталятор і створює чернетку релізу. Після публікації **Telegram Release Post** надсилає пост у канал (секрети `TELEGRAM_BOT_TOKEN`, `TELEGRAM_CHAT_ID`). Вбудований вхід Google — із секретів `GOOGLE_CLIENT_ID` і `GOOGLE_CLIENT_SECRET`.

## Ліцензія

[MIT](LICENSE) © 2026 Dmytro Brychnik. Шрифти в `fonts/` — під власними ліцензіями (SIL OFL 1.1, Apache 2.0), див. [`fonts/README.md`](fonts/README.md). whisper.cpp — MIT, FFmpeg — GPL/LGPL, yt-dlp — Unlicense.

<div align="center">

[Політика конфіденційності](https://dimonchikk.github.io/ViralForge/privacy.html) · [Умови використання](https://dimonchikk.github.io/ViralForge/terms.html)

</div>
