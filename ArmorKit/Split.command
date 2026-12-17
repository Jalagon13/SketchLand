#!/bin/zsh
set -eu
cd "${0:A:h}"
input=${1:-}
if [[ -z "$input" ]]; then
 input=$(osascript -e 'POSIX path of (choose file with prompt "Choose your transparent 768 × 512 armor PNG" of type {"public.png"})')
fi
info=$(sips -g pixelWidth -g pixelHeight -g hasAlpha "$input")
if [[ "$info" != *"pixelWidth: 768"* || "$info" != *"pixelHeight: 512"* || "$info" != *"hasAlpha: yes"* ]]; then
 echo "Export Iron_Frames as a transparent 768 × 512 PNG first."
 exit 1
fi
out=$(mktemp -d "${input:r}_pieces.XXXXXX")
function cropArmorPiece() {
 sips -c "$5" "$4" --cropOffset "$3" "$2" "$input" --out "$out/$1.png" >/dev/null
}
cropArmorPiece Helmet 53 53 150 150
cropArmorPiece Chestplate 347 73 73 110
cropArmorPiece RightShoulder 606 88 68 80
cropArmorPiece LeftShoulder 90 344 76 80
cropArmorPiece RightBoot 344 340 80 88
cropArmorPiece LeftBoot 604 340 71 87
echo "Saved six pieces in $out"
