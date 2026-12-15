#!/usr/bin/env bash
# Mac 版 DJ1 の Info.plist を、ひな形（build/mac/Info.plist.template）の版数と実行ファイル名を置き換えて作る。
# リリースのワークフロー（.github/workflows/release.yml）の Mac のジョブから呼ぶ。
#
# 使い方: build/mac/make-info-plist.sh --version 0.11.0-beta.1 --executable Dj1 --output out/Info.plist
#   --version    アプリの版数（安定版 0.11.0、開発者版 0.11.0-beta.1）
#   --executable .app の Contents/MacOS にある起動する実行ファイルの名前
#   --output     作る Info.plist
set -euo pipefail

version=''
executable=''
output=''

fail() { echo "エラー: $*" >&2; exit 1; }

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version)    version="${2:-}"; shift 2 ;;
    --executable) executable="${2:-}"; shift 2 ;;
    --output)     output="${2:-}"; shift 2 ;;
    *) fail "知らない引数です: $1" ;;
  esac
done

# 版数は release.yml と同じ形だけ（安定版・開発者版）
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?$ ]] || fail "--version の形式が正しくありません: '${version}'"
# 実行ファイル名は英数字と . _ - だけ（XML に埋め込むため）
[[ "$executable" =~ ^[A-Za-z0-9._-]+$ ]] || fail "--executable の名前が正しくありません: '${executable}'"
[[ -n "$output" ]] || fail "--output を指定してください"

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
mkdir -p "$(dirname "$output")"
# CFBundleVersion は数字と点だけにする決まりのため、開発者版の「-beta.N」を除いた版数を使う
bundle_version="${version%%-*}"
sed -e "s/__VERSION__/${version}/g" -e "s/__BUNDLE_VERSION__/${bundle_version}/g" -e "s/__EXECUTABLE__/${executable}/g" "$script_dir/Info.plist.template" > "$output"

# 置き換え漏れがないか確かめる。Mac では plist として正しいかも確かめる
if grep -q '__[A-Z]*__' "$output"; then fail "置き換えていない項目があります: $output"; fi
if command -v plutil >/dev/null 2>&1; then plutil -lint "$output"; fi
echo "作成しました: ${output}（版数 ${version}、実行ファイル ${executable}）"
