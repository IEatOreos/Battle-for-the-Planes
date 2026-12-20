#!/bin/bash
# Compiles the deck editor's code together with the Unity stand-in into uishot.exe (see README.md).
#   CSC = how to run the C# compiler (default: csc)     NEWTONSOFT = path to Newtonsoft.Json.dll
#   EXTRA_REFS = more -r: options (Mono needs -r:.../Facades/netstandard.dll for a netstandard Newtonsoft)
set -e
cd "$(dirname "$0")/../.."
OUT=${OUT:-tools/uishot/out}
mkdir -p "$OUT"
SCRIPTS=client-unity/Assets/Scripts
${CSC:-csc} -nologo -langversion:9 -nowarn:0649,0414,0169,0618,0067,0108,0660,0661 -out:"$OUT/uishot.exe" -r:"${NEWTONSOFT:?set NEWTONSOFT to Newtonsoft.Json.dll}" \
  $EXTRA_REFS tools/uishot/UnityStub.cs tools/uishot/FakeCardImages.cs tools/uishot/MenuStubs.cs tools/uishot/Shots.cs \
  $SCRIPTS/UIKit.cs $SCRIPTS/MenuKit.cs $SCRIPTS/MenuMotion.cs $SCRIPTS/DeckBuilderKit.cs $SCRIPTS/DeckBuilder.cs $SCRIPTS/DeckBuilderPopups.cs $SCRIPTS/DeckBuilderCrafting.cs $SCRIPTS/WildcardArt.cs \
  $SCRIPTS/MainMenu.cs $SCRIPTS/DeckBoxView.cs $SCRIPTS/DeckSurface.cs $SCRIPTS/MainMenuMatchSetup.cs $SCRIPTS/MainMenuOpponent.cs $SCRIPTS/AiSetup.cs $SCRIPTS/Backdrop.cs $SCRIPTS/SettingsView.cs $SCRIPTS/Settings.cs \
  $SCRIPTS/MenuWallpapers.cs $SCRIPTS/WallpaperPicker.cs \
  $SCRIPTS/MainMenuFrame.cs $SCRIPTS/MainMenuSounds.cs $SCRIPTS/MainMenuDebug.cs $SCRIPTS/MainMenuHome.cs $SCRIPTS/MainMenuHomePanels.cs $SCRIPTS/MainMenuProfile.cs $SCRIPTS/MainMenuPacks.cs \
  $SCRIPTS/PackWrap.cs $SCRIPTS/PackFx.cs $SCRIPTS/MainMenuStore.cs $SCRIPTS/MainMenuStarters.cs $SCRIPTS/MainMenuPlayBlade.cs $SCRIPTS/MainMenuRanked.cs $SCRIPTS/MainMenuWatch.cs $SCRIPTS/WatchControls.cs $SCRIPTS/MainMenuMastery.cs $SCRIPTS/MainMenuAchievements.cs $SCRIPTS/MainMenuEvents.cs $SCRIPTS/MainMenuEventViews.cs $SCRIPTS/Meta/*.cs \
  $SCRIPTS/BattleCues.cs $SCRIPTS/DeckLibraryPlace.cs
cp "$NEWTONSOFT" "$OUT/"
echo "built $OUT/uishot.exe"
