@echo off
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /out:NekoPointer.exe /resource:assets\pat.wav,pat.wav /resource:assets\pats.wav,pats.wav Program.cs Cat.cs CatDraw.cs Tests.cs
