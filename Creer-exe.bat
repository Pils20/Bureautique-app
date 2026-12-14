@echo off
REM Cree BlopbLauncher (BureautiqueApp.exe) dans le dossier "App", PRET A DONNER :
REM  - autonome : .NET est inclus, rien a installer sur l'autre PC
REM  - un seul exe + le dossier Assets (terminal de l'onglet IA locale)
REM  - et un zip "BlopbLauncher-portable.zip" a envoyer a un collegue
cd /d "%~dp0"
if exist App rmdir /s /q App
dotnet publish BureautiqueApp.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none -o App
if errorlevel 1 (
  echo.
  echo ERREUR pendant la creation de l'exe.
  pause
  exit /b 1
)
powershell -NoProfile -Command "Compress-Archive -Path 'App\*' -DestinationPath 'BlopbLauncher-portable.zip' -Force"
echo.
echo Termine !
echo  - L'exe est dans le dossier App (BureautiqueApp.exe)
echo  - Le zip a donner est BlopbLauncher-portable.zip
echo Sur l'autre PC : dezipper, lancer l'exe. Les composants (AMD / NVIDIA / Intel) sont detectes tout seuls.
pause
