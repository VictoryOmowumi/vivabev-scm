#!/usr/bin/env bash
# One-time setup for an Amazon Linux 2023 EC2 instance. Paste into "User data" when launching it
# (Advanced details), or run it once with sudo. Installs Docker and Compose and adds swap.
set -euo pipefail

dnf install -y docker
systemctl enable --now docker

# Docker Compose v2 as a Docker CLI plugin
mkdir -p /usr/local/lib/docker/cli-plugins
curl -fsSL "https://github.com/docker/compose/releases/latest/download/docker-compose-linux-$(uname -m)" \
  -o /usr/local/lib/docker/cli-plugins/docker-compose
chmod +x /usr/local/lib/docker/cli-plugins/docker-compose

# t3.micro has 1 GB of memory; 2 GB of swap keeps a busy moment from killing the app
if [ ! -f /swapfile ]; then
  fallocate -l 2G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  echo '/swapfile swap swap defaults 0 0' >> /etc/fstab
fi

mkdir -p /opt/vivabev
