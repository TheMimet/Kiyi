#!/bin/bash
# Yayın klasöründen tek dosyalık kurulum üretir. Gereken: makensis (NSIS 3).
# Örnek: kurulum/derle.sh publish 1.0.0 Kiyi-Kurulum.exe
set -euo pipefail
yayin=$(realpath "$1"); surum=$2; cikti=$(realpath -m "$3"); t=$(mktemp -d); trap 'rm -rf "$t"' EXIT
cd "$yayin"
# Kaldırma yalnızca kurulan dosyaları siler; klasöre sonradan konan bir şeye dokunmaz.
# OKU.txt ve hazir, zip ile klasör olarak kullananlar içindir.
find . -type f ! -name hazir ! -name OKU.txt -printf '%P\n' | sort | while read -r f; do
  d=$(dirname "$f"); w=${f//\//\\}; [ "$d" = . ] && o='$INSTDIR' || o="\$INSTDIR\\${d//\//\\}"
  echo "SetOutPath \"$o\"" >> "$t/kur.nsh"; echo "File \"$yayin/$f\"" >> "$t/kur.nsh"; echo "Delete \"\$INSTDIR\\$w\"" >> "$t/sil.nsh"
done
echo 'SetOutPath "$INSTDIR"' >> "$t/kur.nsh"
find . -mindepth 1 -depth -type d -printf '%P\n' | while read -r d; do echo "RMDir \"\$INSTDIR\\${d//\//\\}\"" >> "$t/sil.nsh"; done
cd "$OLDPWD/$(dirname "$0")"
makensis -V2 -INPUTCHARSET UTF8 -DSURUM="$surum" -DCIKTI="$cikti" -DLISTE_KUR="$t/kur.nsh" -DLISTE_SIL="$t/sil.nsh" kiyi.nsi
