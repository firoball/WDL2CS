#!/bin/sh
# Transpiles all WDL files of the current folder with the debug build.
transpiler="$(cd "$(dirname "$0")" && pwd)/../code/bin/debug/WDL2CS"

echo "$(date +%T) Running Parser..."
echo
for file in *.[wW][dD][lL]; do
    [ -e "$file" ] || continue
    "$transpiler" "$file" || echo ". $file"
done
echo
echo "$(date +%T) Finished."
