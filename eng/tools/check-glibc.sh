#!/bin/bash

# Fails if a Linux executable needs a newer glibc than the version given. The glibc on the build
# machine decides what the executable needs, and it won't start on a distribution with an older one.
# The release workflow runs this on each Linux build. Needs objdump, from binutils.

set -e
set -o pipefail

if [[ "$#" -ne 2 ]]; then
    echo "Usage: $0 <executable> <newest glibc allowed>"
    echo "Example: $0 taskmon 2.28"
    exit 1
fi

executable="$1"
allowed="$2"

symbols="$(objdump -T "$executable")"
needed="$(grep -oE 'GLIBC_[0-9]+(\.[0-9]+)+' <<< "$symbols" | sed 's/GLIBC_//' | sort -uV | tail -n 1 || true)"

if [[ -z "$needed" ]]; then
    echo "Error: $executable names no glibc version, so it can't be checked."
    exit 1
fi

if [[ "$(printf '%s\n' "$needed" "$allowed" | sort -V | tail -n 1)" != "$allowed" ]]; then
    echo "Error: $executable needs glibc $needed, newer than the $allowed allowed. The symbols that need it:"
    grep -F "GLIBC_$needed)" <<< "$symbols" | awk '{ print "  " $NF }'
    exit 1
fi

echo "$executable needs glibc $needed or newer ($allowed allowed)."
