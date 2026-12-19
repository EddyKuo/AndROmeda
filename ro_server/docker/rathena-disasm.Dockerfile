# V2 (docs/2-dev/22-server/227-csharp-server-prd.md §9.4, M0-9): rathena's map-server with
# DEBUG_DISASM on, plus a patch that only prints "@@DISASM <file>:<line>" before
# each disassembly block. Build context: upstream/rathena (read-only, F10);
# the patch comes from the named context "patches"
# (ro_server/tests/RoServer.Scripting.Tests/Fixtures). See compose.disasm.yml.
FROM ubuntu:24.04
ARG PACKETVER=20260219
RUN apt-get update \
 && apt-get install -y --no-install-recommends build-essential cmake libmariadb-dev libmariadb-dev-compat \
      zlib1g-dev libpcre3-dev patch \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /rathena
COPY . .
COPY --from=patches rathena-disasm-fileline.patch /tmp/
RUN patch -p1 < /tmp/rathena-disasm-fileline.patch
RUN cmake -S . -B /build -DCMAKE_BUILD_TYPE=Release "-DPACKETVER=${PACKETVER}" -DENABLE_WEB_SERVER=OFF \
      -DCMAKE_CXX_FLAGS=-DDEBUG_DISASM \
 && cmake --build /build --target map-server -j"$(nproc)"
RUN set -e; for d in conf db conf/msg_conf; do mkdir -p "$d/import"; cp --update=none "$d"/import-tmpl/* "$d/import/"; done
CMD ["./map-server"]
