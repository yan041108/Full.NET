#!/usr/bin/env bash
set -euo pipefail

source_dir="${1:?}"
output="${2:?}"
classes="$(mktemp -d)"
profile="$(mktemp -d)"

/opt/ocr/bin/python -B "$source_dir/generate_fixtures.py" "$output"
javac -encoding UTF-8 -classpath '/opt/java-libs/*' -d "$classes" \
  "$source_dir/OfficeFixtures.java" "$source_dir/PptVisibilityFixtures.java"
java -Djava.awt.headless=true -classpath "$classes:/opt/java-libs/*" OfficeFixtures "$output"
java -Djava.awt.headless=true -classpath "$classes:/opt/java-libs/*" PptVisibilityFixtures "$output/hidden.ppt"

# 在夹具镜像中转换来源文件；解析验收使用未经扩展的生产镜像。
writer=(libreoffice "-env:UserInstallation=file://$profile" --headless)
"${writer[@]}" '--infilter=Text (encoded):UTF8,LF,Noto Sans CJK SC,en-US' \
  --convert-to 'doc:MS Word 97' --outdir "$output" "$output/source.txt"
embedded="$(mktemp -d)"
"${writer[@]}" --convert-to 'doc:MS Word 97' --outdir "$embedded" "$output/source.docx"
cp "$embedded/source.doc" "$output/embedded.doc"
for extension in wmf emf; do
  "${writer[@]}" --convert-to "$extension:draw_${extension}_Export" --outdir "$output" "$output/source.svg"
  test -s "$output/source.$extension"
done
cp "$output/source.jpg" "$output/source.jpeg"
cp "$output/source.tif" "$output/source.tiff"
cp "$output/source.html" "$output/source.htm"
