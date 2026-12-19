# rathena built from the read-only submodule (the build context is
# ../upstream/rathena; nothing is written there). PACKETVER follows
# docs/1-guide/106-version-matrix.md §7.
FROM ubuntu:24.04
ARG PACKETVER=20260219
RUN apt-get update \
 && apt-get install -y --no-install-recommends build-essential cmake libmariadb-dev libmariadb-dev-compat \
      zlib1g-dev libpcre3-dev \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /rathena
COPY . .
# rathena's CMake build (its Makefile races on obj/ directories under -j).
# The binaries land in /rathena (CMAKE_RUNTIME_OUTPUT_DIRECTORY).
RUN cmake -S . -B /build -DCMAKE_BUILD_TYPE=Release "-DPACKETVER=${PACKETVER}" -DENABLE_WEB_SERVER=OFF \
 && cmake --build /build -j"$(nproc)"
# What "make" would do: seed the import folders from their templates.
# set -e stops on the first failed copy (a for loop alone reports only the last
# one); --update=none keeps existing files without the non-zero exit that
# `cp -n` gives for skipped files in newer coreutils.
RUN set -e; for d in conf db conf/msg_conf; do mkdir -p "$d/import"; cp --update=none "$d"/import-tmpl/* "$d/import/"; done
EXPOSE 6900 6121 5121
CMD ["/bin/bash", "/start.sh"]
