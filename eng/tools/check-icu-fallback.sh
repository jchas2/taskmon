#!/bin/bash

# Fails if a Linux executable doesn't run, or loses its translations, on a machine without ICU. Run
# it after removing ICU.

set -e
set -o pipefail

if [[ "$#" -ne 1 ]]; then
    echo "Usage: $0 <executable>"
    exit 1
fi

executable="$1"
icu="$(find /usr/lib /usr/lib64 -name 'libicuuc.so.*')"

if [[ -n "$icu" ]]; then
    echo "Error: ICU is still installed, so this check would prove nothing:"
    echo "$icu"
    exit 1
fi

unset LC_ALL LC_MESSAGES TASKMON_UI_LANGUAGE
export LANG=C

# taskmon --help exits with 1; anything else is a crash.
help_text() {
    local text
    text="$("$executable" "$@" --help 2>&1)" || [[ "$?" -eq 1 ]] || return 1
    echo "$text"
}

"$executable" --version

english="$(help_text --lang en-GB)"
german="$(help_text --lang de)"
regional="$(help_text --lang de-DE)"
system="$(LANG=de_DE.UTF-8 help_text)"
failed=0

if [[ "$german" == "$english" ]]; then
    echo "Error: --lang de shows English."
    failed=1
fi

if [[ "$regional" != "$german" ]]; then
    echo "Error: --lang de-DE doesn't show German."
    failed=1
fi

if [[ "$system" != "$german" ]]; then
    echo "Error: LANG=de_DE.UTF-8 doesn't show German."
    failed=1
fi

if [[ "$failed" -ne 0 ]]; then
    exit 1
fi

echo "$executable runs without ICU."
