# Screenshots 0.12.2 — лицензии поставляемых компонентов

Собственный код Screenshots распространяется под MIT: Copyright (c) 2026 Pavel Shpagin. Полный текст находится в `LICENSE`. Коммерческое использование, изменение и распространение собственного кода разрешены на условиях MIT. Сторонние компоненты сохраняют отдельные условия.

## OCR в этой версии

Прежний пакет UB Mannheim с 35 нативными файлами заменён собственной сборкой из четырёх зафиксированных исходных архивов. В `ocr` находится один нативный файл `tesseract.exe` (3 371 520 байт). Единственный прямой PE-импорт — системная Windows `KERNEL32.dll`. Сторонние нативные DLL из прежнего OCR в новый архив не включены.

| Встроенный компонент | Версия | Условия и включённые уведомления |
| --- | --- | --- |
| Tesseract | 5.5.0 | Apache-2.0; `ocr/licenses/Tesseract-Apache-2.0.txt`, AUTHORS и оригинальный README |
| Leptonica | 1.85.0 | BSD-2-Clause; `ocr/licenses/Leptonica-BSD-2-Clause.txt` |
| libpng | 1.6.44 | PNG Reference Library License; `ocr/licenses/libpng-LICENSE.txt`, AUTHORS |
| zlib | 1.3.1 | zlib license; `ocr/licenses/zlib-LICENSE.txt` |
| Модели rus/eng/spa/fra/deu | Файлы зафиксированы SHA-256 | Apache-2.0, текст включён; источник: tessdata_fast |
| Microsoft STL, заголовки используемого компилятора | MSVC 14.51.36231 | Apache-2.0 WITH LLVM-exception; `ocr/licenses/Microsoft-STL-Apache-LLVM.txt` |
| Microsoft C/C++ release runtime, статически включённый код | MSVC 14.51.36231 | Отдельные Microsoft Software License Terms; copyright и официальная ссылка поставщика в `ocr/licenses/Microsoft-C-Runtime-NOTICE.txt` |

Leptonica, PNG, zlib и Tesseract связаны статически. Статическое связывание не отменяет их лицензий. Отключены TIFF/JBIG, GIF/JPEG/WebP/OpenJPEG, libarchive, curl, OpenMP, обучающие и тестовые утилиты. Поэтому прежние JBIG-KIT, GNU iconv/intl/idn2/unistring и GCC DLL больше не входят в OCR. Не заявляется отсутствие каких-либо упоминаний GPL в оригинальных исходниках/файлах сборки upstream: архивы источников сохранены без изменений, и лицензии соответствующих исходных файлов остаются применимы к ним.

Оригинальные исходные архивы, сценарий сборки, полные открытые лицензии и параметры компиляции собраны в **Screenshots-0.11.1-OCR-Sources.zip**. Его SHA-256: `12f7f72502b3c6fa6926b64fbe789900baa66c6915afc52bfaa74cbbf4389ce7`. Рядом с этим файлом в релизе следует публиковать указанный архив. Это предоставленный фактический комплект, а не обещание выдать неизвестные исходники позднее. Для данного нового OCR сохранение исходников также обеспечивает возможность проверить состав и пересобрать его; прежний комплект GPL/LGPL DLL сюда не переносится.

архив исходников OCR фиксирует компилятор, Windows SDK, входные архивы/хеши и выполненные команды. `ocr/components.json` фиксирует каждый распространяемый OCR-файл, его SHA-256 и импорты. Во время сборки проверяется соответствие этих данных. Сценарий сборки не скачивает пакеты. Он предназначен для повторной сборки из указанных источников; побайтовая идентичность между разными компиляторами и датами не обещается.

## Microsoft .NET и условия использования бинарного комплекта

В автономную сборку включены Microsoft .NET Runtime/Desktop Runtime/hostfxr x64. Для Windows-бинарников действует сопровождающая их **Microsoft .NET Library License**, а не только MIT исходного проекта. Фактические полные `runtime/LICENSE.txt` и `runtime/ThirdPartyNotices.txt` сохранены без изменений. Для использования и дальнейшего распространения этих компонентов применяются их собственные условия. Они не перелицензируются под MIT.

Разрешение распространять Microsoft runtime не является разрешением распространять инструменты компилятора. Компилятор, SDK, Visual Studio, debug runtime и установщик VC Redistributable в пользовательский архив не включены. Microsoft рекомендует обновлять статически включённый C++ runtime посредством пересборки приложения; в такой же пересборке обновляются OCR-библиотеки.

Общий файл `THIRD-PARTY-TERMS.txt` отделяет MIT-код редактора от условий сторонних компонентов. Шрифты не раздаются: используются установленные в Windows. Сторонние NuGet-пакеты не подключены. Дополнительно добавленные пользователем изображения или ресурсы могут иметь собственных правообладателей.

## Источники условий

- Tesseract: https://github.com/tesseract-ocr/tesseract/tree/5.5.0
- Языковые модели: https://github.com/tesseract-ocr/tessdata_fast
- Leptonica: https://github.com/DanBloomberg/leptonica/tree/1.85.0
- libpng: https://github.com/pnggroup/libpng/tree/v1.6.44
- zlib: https://github.com/madler/zlib/tree/v1.3.1
- Microsoft STL: https://github.com/microsoft/STL/blob/main/LICENSE.txt
- Microsoft C++ Runtime: https://aka.ms/VCRedistLicense
- Условия и список разрешённого к распространению Microsoft C++ кода: https://visualstudio.microsoft.com/license-terms/ и https://learn.microsoft.com/visualstudio/releases/2026/redistribution
- Статическое связывание Microsoft C++: https://learn.microsoft.com/cpp/windows/deployment-in-visual-cpp#static-linking
- Условия .NET: https://github.com/dotnet/core/blob/main/license-information.md и https://dotnet.microsoft.com/en-us/dotnet_library_license.htm

Состояние относится к составу 0.12.2. Старые архивы 0.11.0 и ниже сохраняют свой прежний набор зависимостей; этот документ не меняет их задним числом.
