#!/bin/bash
# Yayın klasöründen tek dosyalık kurulum üretir. Gereken: makensis (NSIS 3).
# Örnek: kurulum/derle.sh publish 1.2.0 Kiyi-Kurulum.exe
set -euo pipefail
yayin=$(realpath "$1"); surum=$2; cikti=$(realpath -m "$3"); t=$(mktemp -d); trap 'rm -rf "$t"' EXIT
cd "$yayin"
# OKU.txt, uygulamayı klasör olarak kullananlar içindir.
find . -type f ! -name OKU.txt -printf '%P\n' | sort | while read -r f; do
  d=$(dirname "$f"); w=${f//\//\\}; [ "$d" = . ] && o='$INSTDIR-yeni' || o="\$INSTDIR-yeni\\${d//\//\\}"
  echo "SetOutPath \"$o\"" >> "$t/ac.nsh"; echo "File \"$yayin/$f\"" >> "$t/ac.nsh"
  [ "$d" = . ] || echo "CreateDirectory \"\$INSTDIR\\${d//\//\\}\"" >> "$t/tasi.nsh"
  echo "Push \"$w\"" >> "$t/tasi.nsh"; echo "Call Tasi" >> "$t/tasi.nsh"
done
cd "$OLDPWD/$(dirname "$0")"
makensis -V2 -INPUTCHARSET UTF8 -DSURUM="$surum" -DCIKTI="$cikti" -DLISTE_AC="$t/ac.nsh" -DLISTE_TASI="$t/tasi.nsh" kiyi.nsi
