# Third-party notices / Drittanbieter-Hinweise

Gimbo Converter itself is licensed under the [MIT License](LICENSE). The release download also contains
the third-party software listed below, each under its own license.

Gimbo Konverter selbst steht unter der [MIT-Lizenz](LICENSE). Der Download im Release enthält zusätzlich
die folgende Software anderer Hersteller, jeweils unter deren eigener Lizenz.

---

## FFmpeg

- **Included / Enthalten:** `ffmpeg.exe`, `ffprobe.exe` and the shared FFmpeg libraries (`avcodec-*.dll`, `avformat-*.dll`,
  `avfilter-*.dll`, `avutil-*.dll`, `avdevice-*.dll`, `swscale-*.dll`, `swresample-*.dll`) from the unmodified
  **full shared builds by Gyan Doshi** ([gyan.dev](https://www.gyan.dev/ffmpeg/builds/), `ffmpeg-<version>-full_build-shared`),
  embedded in `Gimbo Converter.exe` and unpacked to `%LOCALAPPDATA%\GimboKonverter\ffmpeg` on first use. `ffplay.exe` is not included.
  The exact version is shown in the app on the ffmpeg page.
- **License / Lizenz:** GNU General Public License, version 3 or later (the build is configured with `--enable-gpl --enable-version3`).
  Full text: [licenses/GPL-3.0.txt](licenses/GPL-3.0.txt) (also included in the release ZIP as `FFmpeg-GPL-3.0.txt`).
- **Libraries contained in the build / Im Build enthaltene Bibliotheken** (selection, each under its own license /
  Auswahl, jeweils unter eigener Lizenz):

  | Library / Bibliothek | Used for / Wofür | License / Lizenz |
  |---|---|---|
  | [x265](https://bitbucket.org/multicoreware/x265_git) | HEVC on the processor / HEVC über den Prozessor | GPL-2.0-or-later |
  | [x264](https://code.videolan.org/videolan/x264) | H.264 on the processor / H.264 über den Prozessor | GPL-2.0-or-later |
  | [SVT-AV1](https://gitlab.com/AOMediaCodec/SVT-AV1) | AV1 on the processor / AV1 über den Prozessor | BSD-3-Clause-Clear + Alliance for Open Media Patent License 1.0 |
  | [libplacebo](https://code.videolan.org/videolan/libplacebo) | HDR → SDR on the graphics card / auf der Grafikkarte | LGPL-2.1-or-later |
  | [Vulkan Loader](https://github.com/KhronosGroup/Vulkan-Loader) | Vulkan access for libplacebo / Vulkan-Zugriff | Apache-2.0 |
  | [shaderc](https://github.com/google/shaderc) / [glslang](https://github.com/KhronosGroup/glslang) | Shader compiler for libplacebo / Shader-Übersetzer | Apache-2.0 / BSD-3-Clause (and others / u. a.) |
  | [dav1d](https://code.videolan.org/videolan/dav1d) | AV1 decoding / AV1 dekodieren | BSD-2-Clause |
  | [libvmaf](https://github.com/Netflix/vmaf) | Quality measurement / Qualitätsmessung | BSD-2-Clause-Patent |
  | [zimg](https://github.com/sekrit-twc/zimg) | `zscale` (HDR → SDR on the processor / über den Prozessor) | WTFPL |
  | [LAME](https://lame.sourceforge.io/) | MP3 | LGPL-2.0-or-later |
  | [nv-codec-headers](https://github.com/FFmpeg/nv-codec-headers), [AMF](https://github.com/GPUOpen-LibrariesAndSDKs/AMF), [libvpl](https://github.com/intel/libvpl) | NVENC/NVDEC, AMD AMF, Intel Quick Sync | MIT |

  The complete list of libraries, versions and licenses of each build is published at
  [gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/) (and in `README.txt` of the build).
  Die vollständige Liste der Bibliotheken, Versionen und Lizenzen jedes Builds steht bei
  [gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/) (und in der `README.txt` des Builds).
- **Copyright:** © the FFmpeg developers, see [ffmpeg.org](https://ffmpeg.org/). FFmpeg is a trademark of Fabrice Bellard.
- **Source code / Quellcode:** FFmpeg source releases are available at [ffmpeg.org/download.html](https://ffmpeg.org/download.html),
  build information and the sources of the libraries contained in the builds at
  [gyan.dev/ffmpeg/builds](https://www.gyan.dev/ffmpeg/builds/). On request, the author of Gimbo Converter provides the
  corresponding source code of the included FFmpeg version for at least three years after the release.
- Gimbo Converter runs FFmpeg as a separate program and does not link against it (the DLLs are only loaded by `ffmpeg.exe`
  and `ffprobe.exe`).
  Gimbo Konverter startet FFmpeg als eigenständiges Programm und bindet es nicht als Bibliothek ein (die DLLs laden nur
  `ffmpeg.exe` und `ffprobe.exe`).
- The optional in-app ffmpeg update downloads the same full shared builds directly from
  [GyanD/codexffmpeg](https://github.com/GyanD/codexffmpeg) (GitHub, the release mirror of gyan.dev).
- Some codecs (for example H.264, HEVC) may be covered by patents in some countries. See
  [ffmpeg.org/legal.html](https://ffmpeg.org/legal.html).

## WPF-UI

- **Version:** 4.3.0 · [github.com/lepoco/wpfui](https://github.com/lepoco/wpfui)
- **License / Lizenz:** MIT · Copyright (c) 2021-2025 Leszek Pomianowski and WPF UI Contributors
- Further notices of components contained in the package:
  [lepoco/wpfui ThirdPartyNotices.txt](https://github.com/lepoco/wpfui/blob/main/ThirdPartyNotices.txt)

## WPF-UI.Abstractions

- **Version:** 4.3.0 · [github.com/lepoco/wpfui](https://github.com/lepoco/wpfui) (dependency of WPF-UI / Abhängigkeit von WPF-UI)
- **License / Lizenz:** MIT · Copyright (c) 2021-2025 Leszek Pomianowski and WPF UI Contributors

## CommunityToolkit.Mvvm

- **Version:** 8.4.2 · [github.com/CommunityToolkit/dotnet](https://github.com/CommunityToolkit/dotnet)
- **License / Lizenz:** MIT · (c) .NET Foundation and Contributors. All rights reserved.
- Further notices of components contained in the package:
  [CommunityToolkit/dotnet ThirdPartyNotices.txt](https://github.com/CommunityToolkit/dotnet/blob/main/ThirdPartyNotices.txt)

## Microsoft.Toolkit.Uwp.Notifications

- **Version:** 7.1.3 · [github.com/CommunityToolkit/WindowsCommunityToolkit](https://github.com/CommunityToolkit/WindowsCommunityToolkit)
  (Windows notifications / Windows-Benachrichtigungen)
- **License / Lizenz:** MIT · (c) .NET Foundation and Contributors. All rights reserved.

## C#/WinRT and Windows SDK projection / C#/WinRT und Windows-SDK-Projektion

- `WinRT.Runtime.dll`, `Microsoft.Windows.SDK.NET.dll` (access to Windows APIs such as notifications /
  Zugriff auf Windows-Schnittstellen wie Benachrichtigungen) · [github.com/microsoft/CsWinRT](https://github.com/microsoft/CsWinRT)
- **License / Lizenz:** MIT · Copyright (c) Microsoft Corporation

## .NET Runtime, WPF and Windows Forms

- The release is published self-contained and includes the .NET 10 runtime.
- **License / Lizenz:** MIT · Copyright (c) .NET Foundation and Contributors ·
  [github.com/dotnet/runtime](https://github.com/dotnet/runtime), [github.com/dotnet/wpf](https://github.com/dotnet/wpf),
  [github.com/dotnet/winforms](https://github.com/dotnet/winforms)
- Further notices of components contained in .NET:
  [dotnet/runtime THIRD-PARTY-NOTICES.TXT](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT)

---

## MIT License (text for the components marked MIT above)

```
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Trademarks / Marken

NVIDIA, AMD, Intel, Apple, Windows and other names are trademarks of their respective owners. Their use here
only describes compatibility and does not imply any endorsement.

NVIDIA, AMD, Intel, Apple, Windows und andere Namen sind Marken ihrer jeweiligen Inhaber. Sie werden hier nur
zur Beschreibung der Kompatibilität genannt, eine Verbindung oder Empfehlung ist damit nicht verbunden.
