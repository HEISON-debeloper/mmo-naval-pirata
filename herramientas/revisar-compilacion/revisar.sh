#!/usr/bin/env bash
# Revisa que el código del juego compile contra las librerías reales de Unity 6000.3.27f2, sin abrir Unity
# (no necesita licencia). Úsalo antes de subir cambios desde una sesión en la nube.
#   bash herramientas/revisar-compilacion/revisar.sh            → compila Assets/Scripts (sin Editor)
# La primera vez descarga el editor de Linux (~2 GB, solo saca las DLL) y el paquete Input System.
set -euo pipefail
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
CACHE="${CACHE:-$HOME/unity-ref}"
HERE="$(cd "$(dirname "$0")" && pwd)"
REV="$(grep -o '([0-9a-f]*)' "$REPO/ProjectSettings/ProjectVersion.txt" | tr -d '()')"
VER="$(grep -o 'm_EditorVersion: [^ ]*' "$REPO/ProjectSettings/ProjectVersion.txt" | cut -d' ' -f2)"
IS_VER="$(grep -o '"com.unity.inputsystem": "[^"]*"' "$REPO/Packages/manifest.json" | cut -d'"' -f4)"
U="$CACHE/Editor/Data"
DOTNET="${DOTNET:-$(command -v dotnet || echo $HOME/dotnet/dotnet)}"
if [ ! -x "$DOTNET" ]; then curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/di.sh && bash /tmp/di.sh --channel 8.0 --install-dir "$HOME/dotnet" >/dev/null; DOTNET="$HOME/dotnet/dotnet"; fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
mkdir -p "$CACHE"
if [ ! -d "$U/Managed/UnityEngine" ]; then
  echo "Descargando DLL de Unity $VER ($REV)…"
  curl -sL "https://download.unity3d.com/download_unity/$REV/LinuxEditorInstaller/Unity-$VER.tar.xz" | tar -xJ -C "$CACHE" --wildcards 'Editor/Data/Managed/UnityEngine/*' 'Editor/Data/Resources/PackageManager/BuiltInPackages/com.unity.ugui/Runtime/*'
fi
if [ ! -d "$CACHE/is/package/InputSystem" ]; then
  mkdir -p "$CACHE/is"; curl -sL "https://download.packages.unity.com/com.unity.inputsystem/-/com.unity.inputsystem-$IS_VER.tgz" | tar xz -C "$CACHE/is"
fi
DEF="UNITY_6000_3_OR_NEWER;UNITY_6000_2_OR_NEWER;UNITY_6000_1_OR_NEWER;UNITY_6000_0_OR_NEWER;UNITY_2023_3_OR_NEWER;UNITY_2023_2_OR_NEWER;UNITY_2023_1_OR_NEWER;UNITY_2022_3_OR_NEWER;UNITY_2022_2_OR_NEWER;UNITY_2022_1_OR_NEWER;UNITY_2021_3_OR_NEWER;UNITY_2021_2_OR_NEWER;UNITY_2021_1_OR_NEWER;UNITY_2020_3_OR_NEWER;UNITY_2020_2_OR_NEWER;UNITY_2020_1_OR_NEWER;UNITY_2019_4_OR_NEWER;UNITY_2019_3_OR_NEWER;UNITY_2019_2_OR_NEWER;UNITY_2019_1_OR_NEWER;UNITY_2018_4_OR_NEWER;UNITY_2018_3_OR_NEWER;UNITY_2018_1_OR_NEWER;UNITY_2017_1_OR_NEWER;UNITY_5_6_OR_NEWER;UNITY_5_3_OR_NEWER;ENABLE_INPUT_SYSTEM;UNITY_INPUT_SYSTEM_ENABLE_UI;UNITY_INPUT_SYSTEM_ENABLE_PHYSICS;UNITY_INPUT_SYSTEM_ENABLE_PHYSICS2D;UNITY_ANDROID;PACKAGE_PHYSICS;PACKAGE_PHYSICS2D;PACKAGE_UITOOLKIT;PACKAGE_ANIMATION;PACKAGE_TILEMAP"
NW='$(NoWarn);CS0618;CS0414;CS0649;CS0169;CS0067;CS0108;CS0162;CS0219;CS0168;CS1998;CS0436'
W="$CACHE/build"; mkdir -p "$W/lib"
proj(){ # nombre, compile-items, refs extra
cat > "$W/$1.csproj" <<P
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>netstandard2.1</TargetFramework><LangVersion>9.0</LangVersion>
<AllowUnsafeBlocks>true</AllowUnsafeBlocks><EnableDefaultCompileItems>false</EnableDefaultCompileItems><GenerateAssemblyInfo>false</GenerateAssemblyInfo>
<AssemblyName>$1</AssemblyName><DefineConstants>$DEF</DefineConstants><NoWarn>$NW</NoWarn></PropertyGroup>
<ItemGroup>$2<Reference Include="$U/Managed/UnityEngine/*.dll" Private="false" />$3</ItemGroup></Project>
P
}
G="$U/Resources/PackageManager/BuiltInPackages/com.unity.ugui/Runtime"
I="$CACHE/is/package/InputSystem"
if [ ! -f "$W/lib/Unity.InputSystem.dll" ]; then
  proj UnityEngine.UI "<Compile Include=\"$G/UGUI/**/*.cs\" />" ""
  "$DOTNET" build "$W/UnityEngine.UI.csproj" -o "$W/lib" -v q >/dev/null
  proj Unity.InputSystem "<Compile Include=\"$I/**/*.cs\" Exclude=\"$I/Editor/**;$I/Runtime/Plugins/InputForUI/**;$I/**/Editor/**\" />" "<Reference Include=\"$W/lib/UnityEngine.UI.dll\" Private=\"false\" />"
  "$DOTNET" build "$W/Unity.InputSystem.csproj" -o "$W/lib" -v q >/dev/null
fi
cp "$HERE/urp-stub.cs.txt" "$W/urp-stub.cs"
proj Juego "<Compile Include=\"$REPO/Assets/Scripts/**/*.cs\" Exclude=\"$REPO/Assets/Scripts/Editor/**\" /><Compile Include=\"$W/urp-stub.cs\" />" "<Reference Include=\"$W/lib/UnityEngine.UI.dll\" Private=\"false\" /><Reference Include=\"$W/lib/Unity.InputSystem.dll\" Private=\"false\" />"
OUT="$("$DOTNET" build "$W/Juego.csproj" -o "$W/out" -v q 2>&1 || true)"
ERR="$(echo "$OUT" | grep -E ' error CS' | sed -E "s|$REPO/||; s/ \[.*//" | sort -u || true)"
if [ -n "$ERR" ]; then echo "$ERR"; echo "ERRORES: $(echo "$ERR" | wc -l)"; exit 1; fi
echo "OK: compila sin errores (Unity $VER, Input System $IS_VER; URP con stub)"
