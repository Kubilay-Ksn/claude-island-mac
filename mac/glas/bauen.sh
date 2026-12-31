#!/bin/bash
# Baut die Glas-Erweiterung neu. Geht unter Linux mit clang und lld, ein Mac ist nicht nötig.
set -e; cd "$(dirname "$0")"
for a in arm64 x86_64; do
  clang -target $a-apple-macos13 -O2 -Wall -ffreestanding -fno-stack-protector -fvisibility=hidden -c glas.c -o /tmp/glas-$a.o
  ld64.lld -arch $a -platform_version macos 13.0 13.0 -bundle -undefined dynamic_lookup -o glas-$a.node /tmp/glas-$a.o libSystem.tbd libobjc.tbd
done
