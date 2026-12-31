#!/bin/bash
# Legt Bilder und Protokolle vorübergehend auf dem Testzweig ab (testbilder/<name>), nie auf main.
set -e; [ "$GITHUB_REF_NAME" != main ]
mkdir -p "testbilder/$1"; cp -r ergebnis/. "testbilder/$1/"; git add testbilder
git -c user.name=Test -c user.email=test@users.noreply.github.com commit -qm "Testbilder $1"
for i in 1 2 3 4 5; do git push -q origin "HEAD:$GITHUB_REF_NAME" && exit 0; git -c user.name=Test -c user.email=test@users.noreply.github.com pull -q --rebase --autostash origin "$GITHUB_REF_NAME"; done; exit 1
