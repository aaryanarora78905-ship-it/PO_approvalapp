#!/bin/sh
# Render scans 0.0.0.0:$PORT (10000 unless the dashboard overrides it).
# The Dockerfile ENV cannot see that value, so bind here at startup.
PORT="${PORT:-10000}"
export ASPNETCORE_URLS="http://0.0.0.0:${PORT}"
export DISPLAY="${DISPLAY:-:99}"

echo "PO Approval API binding ${ASPNETCORE_URLS}"

display_socket() {
  num="${DISPLAY#:}"
  num="${num%%.*}"
  echo "/tmp/.X11-unix/X${num}"
}

# Virtual display for the GST portal browser. The API must still come up if Xvfb fails.
mkdir -p /tmp/.X11-unix
chmod 1777 /tmp/.X11-unix 2>/dev/null || true
if [ ! -S "$(display_socket)" ]; then
  Xvfb "$DISPLAY" -screen 0 1280x900x24 -ac -nolisten tcp -noreset >/tmp/xvfb.log 2>&1 &
fi
i=0
while [ "$i" -lt 40 ]; do
  if [ -S "$(display_socket)" ]; then
    break
  fi
  i=$((i + 1))
  sleep 0.2
done
if [ ! -S "$(display_socket)" ]; then
  echo "Xvfb did not open DISPLAY ${DISPLAY}"
  if [ -f /tmp/xvfb.log ]; then
    cat /tmp/xvfb.log
  fi
fi
if ! command -v google-chrome-stable >/dev/null 2>&1; then
  echo "google-chrome-stable is not on PATH"
fi
if ! command -v Xvfb >/dev/null 2>&1; then
  echo "Xvfb is not on PATH"
fi

exec dotnet POApprovalAPI.dll
