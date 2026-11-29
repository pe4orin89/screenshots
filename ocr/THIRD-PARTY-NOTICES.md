# Screenshots bundled OCR

Locally built Tesseract 5.5.0 + Leptonica 1.85.0 + libpng 1.6.44 + zlib 1.3.1.
These libraries are linked statically into tesseract.exe. Its only PE import is Windows KERNEL32.dll.
Optional TIFF/JBIG, GIF/JPEG/WebP/OpenJPEG, curl, libarchive and OpenMP support are disabled.
No native DLLs from the previous UB Mannheim package are included.

Tesseract and the rus/eng/spa/fra/deu language models: Apache-2.0.
Leptonica: BSD-2-Clause. libpng: PNG Reference Library License. zlib: zlib license.
Microsoft STL: Apache-2.0 WITH LLVM-exception; release MSVC CRT: separate Microsoft terms.
Full upstream licenses, authors and Microsoft runtime references are in licenses/.
The separate OCR source archive records source hashes, toolchain and build commands.

Source companion: Screenshots-0.11.1-OCR-Sources.zip
SHA-256: 12f7f72502b3c6fa6926b64fbe789900baa66c6915afc52bfaa74cbbf4389ce7

Language data upstream: https://github.com/tesseract-ocr/tessdata_fast
The MIT license of the editor does not replace any of these third-party conditions.
