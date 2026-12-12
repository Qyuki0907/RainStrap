@echo off
setlocal
set "rainFramework=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%rainFramework%\csc.exe" set "rainFramework=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%rainFramework%\csc.exe" (
  echo .NET Framework compiler not found.
  exit /b 1
)
pushd "%~dp0"
"%rainFramework%\csc.exe" /nologo /target:exe /out:CompileShader.exe CompileShader.cs
if errorlevel 1 exit /b 1
CompileShader.exe BackgroundAdjust.hlsl BackgroundAdjust.ps
if errorlevel 1 exit /b 1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File build-music-web.ps1 -ResponseFile "%~dp0music-webview.rsp"
if errorlevel 1 (
  popd
  exit /b 1
)
"%rainFramework%\csc.exe" @music-webview.rsp /nologo /target:winexe /platform:anycpu /optimize+ /utf8output /langversion:5 /warn:4 /out:RainStrap.Core.exe /win32manifest:app.manifest /win32icon:rainstrap.ico /resource:Localization.en.tsv,Localization.en.tsv /resource:rainstrap.ico,rainstrap.ico /resource:BackgroundAdjust.ps,BackgroundAdjust.ps /resource:about-avatar.png,about-avatar.png /resource:about-signature.png,about-signature.png /resource:Voidstrap-MIT.txt,Voidstrap-MIT.txt /resource:ServerHop-MIT.txt,ServerHop-MIT.txt /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.dll /reference:System.Core.dll /reference:System.Security.dll /reference:System.Management.dll /reference:Microsoft.CSharp.dll /reference:System.Web.Extensions.dll /reference:"%rainFramework%\WPF\WindowsBase.dll" /reference:"%rainFramework%\WPF\PresentationCore.dll" /reference:"%rainFramework%\WPF\PresentationFramework.dll" /reference:System.Xaml.dll /reference:System.Xml.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll SettingsNavigation.cs ResolutionSettings.cs RobloxFramerate.cs MultiAccountWindow.cs ExtensionWindow.cs Program.cs LauncherLocation.cs LauncherLocationChecks.cs LauncherUpdate.cs LauncherUpdateWindow.cs LauncherUpdateChecks.cs Localization.cs LauncherOptionsWindow.cs AssociatedApps.cs AssociatedAppsSettings.cs AboutArtwork.cs HeaderModeControl.cs LauncherTray.cs LauncherGeneralChecks.cs LauncherGeneralUiChecks.cs ClientAutoUpdate.cs PortableData.cs PortableDataChecks.cs RobloxAppAudio.cs RobloxAudioPanel.cs RobloxAudioChecks.cs MusicModels.cs MusicLibrary.cs MusicLibraryPanel.cs MusicOverlay.cs MusicGameHost.cs MusicGameHostUiChecks.cs MusicLibraryChecks.cs MusicOverlayUiChecks.cs DesktopLyricOptions.cs DesktopLyricInk.cs DesktopLyricWindow.cs DesktopLyricController.cs DesktopLyricPanel.cs DesktopLyricChecks.cs DesktopLyricUiChecks.cs MusicCookies.cs MusicOfficial.cs MusicCookiePanel.cs MusicCookieChecks.cs MusicTimedLyrics.cs MusicLyricStage.cs MusicStreamRelay.cs MusicNetwork.cs MusicPlayer.cs MusicPanel.cs MusicWorkspace.cs MusicCloudWeb.cs MusicKugou.cs MusicKugouLogin.cs PlaylistThumbnail.cs MusicIntegration.cs MusicChecks.cs MusicUiChecks.cs LaunchProtocol.cs BootstrapWindow.cs BootstrapChecks.cs ServerSelection.cs PublicServerWindow.cs ExperienceCatalog.cs ExperienceCatalogPanel.cs RobloxPerformance.cs CrashRecovery.cs AccountSession.cs RecoveryWindow.cs RecoveryChecks.cs RecoveryUiChecks.cs FlagEntryDialog.cs FlagWorkspaceChecks.cs FlagWorkspaceUiChecks.cs FlagWorkspace.cs FlagWorkspaceWindow.cs FlagIntegrationsWindow.cs NvidiaDriver.cs AssetWarpRuntime.cs NativeLauncher.cs ClientDeployment.cs ClientManagementWindow.cs ClientDeploymentChecks.cs InstalledBrowsers.cs BrowserSettings.cs BrowserChecks.cs AccountBrowser.cs MultiInstanceLauncher.cs GraphicsSettings.cs GraphicsApplyService.cs AppearanceSettings.cs AppearanceWindow.cs ThemeDockWindow.cs AppearanceChecks.cs FontFrameChecks.cs LauncherFonts.cs RoundedWindowFrame.cs ColorEditor.cs BackgroundWindow.cs BackgroundColorEffect.cs PanelWindow.cs LaunchPanelView.cs FeatureWindow.cs FeatureServices.cs AccountProfileEditor.cs FeatureTests.cs ModApplyService.cs ModStore.cs ModAssets.cs CommunityModCatalog.cs ModsWorkspace.cs ModOverlaySettings.cs ModGameHud.cs NativeBackdrop.cs SmoothScroll.cs DropDownScrollGuard.cs MemoryManagement.cs SystemMemoryCleaner.cs MemoryChecks.cs ProcessIdentityChecks.cs RobloxProcessIdentity.cs PublicRobloxAccount.cs MemoryPanelIntegration.cs MemoryWindow.cs RobloxWindowCloser.cs PanelTheme.cs PanelMotion.cs WindowBoundsMotion.cs CommandLineLauncher.cs SelfTest.cs UiSmoke.cs AssemblyInfo.cs
set "rainCompileError=%errorlevel%"
del /q music-webview.rsp
if not "%rainCompileError%"=="0" (
  popd
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File build-native.ps1
if errorlevel 1 exit /b 1
echo Build succeeded: Rain Strap v1.3
if /i "%~1"=="--test" (
  if exist "%~dp0test-output\self-test-results.txt" del /q "%~dp0test-output\self-test-results.txt"
  if exist "%~dp0test-output\ui-error.txt" del /q "%~dp0test-output\ui-error.txt"
  start "" /wait "%~dp0RainStrap.exe" --self-test "%~dp0test-output"
  if errorlevel 1 (
    if exist "%~dp0test-output\ui-error.txt" type "%~dp0test-output\ui-error.txt"
    popd
    exit /b 1
  )
  if exist "%~dp0test-output\ui-error.txt" (
    type "%~dp0test-output\ui-error.txt"
    popd
    exit /b 1
  )
  if not exist "%~dp0test-output\self-test-results.txt" (
    echo Self-test did not produce a fresh result.
    popd
    exit /b 1
  )
  type "%~dp0test-output\self-test-results.txt"
)
if /i "%~1"=="--ui-smoke" (
  if exist "%~dp0test-output\ui-check-results.txt" del /q "%~dp0test-output\ui-check-results.txt"
  if exist "%~dp0test-output\ui-error.txt" del /q "%~dp0test-output\ui-error.txt"
  start "" /wait "%~dp0RainStrap.exe" --ui-smoke "%~dp0test-output"
  if errorlevel 1 (
    type "%~dp0test-output\ui-error.txt"
    popd
    exit /b 1
  )
  if exist "%~dp0test-output\ui-error.txt" (
    type "%~dp0test-output\ui-error.txt"
    popd
    exit /b 1
  )
  if not exist "%~dp0test-output\ui-check-results.txt" (
    echo UI smoke did not produce a fresh result.
    popd
    exit /b 1
  )
  type "%~dp0test-output\ui-check-results.txt"
)
popd
exit /b 0



