# A throwaway image for run.sh, which removes it again. It holds nothing but Python, tc and the script.

# python:3.12-slim of 2026-12-19: Python 3.12.16 on Debian 13 (DEPENDENCIES.md).
FROM python@sha256:d348349087e79cfc52b4a3eda389c62ff9cee8f71f01cafb9e0f4e3e7eb70c14
# From Debian's archive of one day, which keeps every version. apt still checks Debian's signature, only not its age.
RUN rm /etc/apt/sources.list.d/* \
 && echo "deb [check-valid-until=no signed-by=/usr/share/keyrings/debian-archive-keyring.pgp]" \
      "http://snapshot.debian.org/archive/debian/20261218T000000Z trixie main" > /etc/apt/sources.list \
 && apt-get update -qq \
 && apt-get install -y -qq --no-install-recommends iproute2=6.15.0-1 \
 && rm -rf /var/lib/apt/lists/*
COPY bad_wifi.py /
ENTRYPOINT ["python", "/bad_wifi.py"]
