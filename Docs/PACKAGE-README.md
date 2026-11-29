# Screenshots {{VERSION}}

Локальный редактор скриншотов для Windows x64. Интерфейс и OCR: русский, английский, испанский, французский и немецкий.

## Запуск

Распакуйте всю папку и запустите **Screenshots.exe**. Если предыдущая версия работает, завершите её через «Выйти» в меню трея. Не переносите EXE отдельно от остальных файлов.

В архиве Standalone уже есть .NET и OCR. Интернет, установленный Tesseract и языковые пакеты Windows для распознавания не нужны. Архив Windows без Standalone требует .NET Desktop Runtime 10 x64.

## Раздельные настройки инструментов

- Выберите инструмент без выделенного объекта: цвет, заливка, толщина и другие параметры запоминаются для этого инструмента.
- Выделите объект: изменения относятся к нему. Настройки новых объектов остаются прежними.
- «Стили» → «Запомнить для инструмента» запоминает оформление выбранного объекта для соответствующего инструмента.
- «Общие цвета инструментов» в окне цвета объединяет цвет и заливку для дальнейшего рисования. Выключение возвращает индивидуальные цвета. Для переключения режима снимите выделение или повторно нажмите кнопку инструмента.
- Сохранённый стиль содержит настройки всех инструментов. В карточке можно выбирать инструмент и редактировать его параметры. Выбор набора настраивает дальнейшее рисование; «Применить к выделению» меняет выделенные объекты.

Для нумерации отдельно задаются «Цвет номера» и «Цвет круга»; оба сохраняются в стиле.

Для проверки: задайте стрелке красный цвет, прямоугольнику — синий. Переключайтесь между ними: каждый должен сохранять своё оформление.

## Основные команды

Ctrl+N — чистый холст; Ctrl+O — открыть; Ctrl+V — вставить в текущую вкладку; Ctrl+Shift+V — вставить новой вкладкой. Ctrl+S — сохранить. Ctrl+Z — отменить. Ctrl+колесо — масштаб у указателя. F1 — подробная справка.

Настройки и вкладки хранятся в `data` рядом с EXE, если папка доступна для записи; иначе — в профиле пользователя. Точный путь указан в настройках. При обновлении переносите свою папку данных только при завершённом приложении. Пользовательские данные в этот архив не включены.

## English quick start

Extract the entire folder and run **Screenshots.exe**. Exit any previous instance from its tray menu first. The Standalone package includes .NET and offline OCR for RU/EN/ES/FR/DE. Keep all files together.

Each tool keeps its own settings. With an object selected, edits affect that object. Use Styles → Remember for this tool to remember its appearance. Shared tool colours apply to future drawing; switching them off restores independent colours. Select a saved preset to load drawing defaults; Apply style updates the selection. F1 opens help. Interface language and OCR languages are selected separately in Settings.

MIT License — Copyright (c) 2026 Pavel Shpagin. Third-party components retain their licenses; see LICENSE, THIRD-PARTY-TERMS.txt, THIRD-PARTY-LICENSES.md and ocr/licenses. The Standalone package also includes Microsoft .NET license notices in runtime.
