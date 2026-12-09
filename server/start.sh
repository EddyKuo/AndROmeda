#!/bin/bash
# Runs the three rathena servers in one container (as PID 1) and stops when any
# exits. `docker stop` sends SIGTERM to PID 1 only, so the trap passes it on to
# the servers and waits for them; rathena shuts down cleanly (saving
# characters) on SIGTERM (rathena src/common/core.cpp sig_proc ->
# signal_shutdown).
set -euo pipefail
cd /rathena

pids=()
stopping=0

stop_all() {
    stopping=1
    trap - TERM INT
    for pid in "${pids[@]}"; do
        kill -TERM "$pid" 2>/dev/null || true
    done
    for pid in "${pids[@]}"; do
        wait "$pid" 2>/dev/null || true
    done
}
trap 'stop_all; exit 0' TERM INT

# Waits until a server accepts connections on its port instead of a fixed
# sleep; gives up when the process died or after 180 s (inference: generous
# for a cold map-server start that loads the whole db).
wait_port() {
    local pid=$1 port=$2 name=$3
    for _ in $(seq 1 360); do
        if ! kill -0 "$pid" 2>/dev/null; then
            echo "start.sh: $name exited during start-up" >&2
            return 1
        fi
        if (exec 3<>"/dev/tcp/127.0.0.1/$port") 2>/dev/null; then
            return 0
        fi
        sleep 0.5
    done
    echo "start.sh: $name did not open port $port within 180 s" >&2
    return 1
}

# Ports: rathena conf/login_athena.conf login_port 6900,
# conf/char_athena.conf char_port 6121, conf/map_athena.conf map_port 5121.
start() {
    local name=$1 port=$2
    "./$name" &
    local pid=$!
    pids+=("$pid")
    if ! wait_port "$pid" "$port" "$name"; then
        stop_all
        exit 1
    fi
}

start login-server 6900
start char-server 6121
start map-server 5121

# Any server exiting ends the container; the others are stopped cleanly first.
# (A SIGTERM arriving here runs the trap, which exits 0 itself.)
status=0
wait -n || status=$?
if [ "$stopping" -eq 0 ]; then
    echo "start.sh: a server exited (status $status); stopping the others" >&2
    stop_all
fi
exit 1
