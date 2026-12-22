# Shared settings and helpers of the container scripts. Sourced, not executed.

readonly APP_ID=1284190
readonly SERVER_USER=planetcrafter
readonly GAME_DIR=/server/game
readonly DATA_DIR=/server/data
readonly STEAM_HOME=/server/steam
readonly STEAMCMD_DIR=$STEAM_HOME/steamcmd
readonly STEAM_LOCK=$STEAM_HOME/.lock
readonly STEAM_USER_FILE=$STEAM_HOME/username
readonly STEAM_LOGIN_STAMP=$STEAM_HOME/login.stamp
readonly IMAGE_DIR=/opt/planetcrafter
readonly GAME_EXE="$GAME_DIR/Planet Crafter.exe"
readonly BEPINEX_LOG=$GAME_DIR/BepInEx/LogOutput.log
readonly COMMAND_INBOX=$DATA_DIR/Commands

log() { printf '[container] %s\n' "$*"; }
warn() { printf '[container] WARNING: %s\n' "$*"; }

# Removes terminal color codes (SteamCMD writes them even into pipes).
strip_colors() { sed -u 's/\x1b\[[0-9;]*m//g'; }

# Runs the calling script again as the server user when it was started as root (for example
# through 'docker compose exec'), so that every file it creates belongs to the server user.
run_as_server_user() {
    if [ "$(id -u)" = 0 ]; then
        exec setpriv --reuid="$SERVER_USER" --regid="$SERVER_USER" --init-groups \
            env HOME="/home/$SERVER_USER" "$0" "$@"
    fi
}

# Unpacks SteamCMD into the Steam volume on first use; it updates itself from then on.
install_steamcmd() {
    if [ ! -x "$STEAMCMD_DIR/steamcmd.sh" ]; then
        log "Installing SteamCMD into $STEAMCMD_DIR."
        mkdir -p "$STEAMCMD_DIR"
        tar -xzf "$IMAGE_DIR/steamcmd_linux.tar.gz" -C "$STEAMCMD_DIR"
    fi
}

# Runs SteamCMD with the Steam volume as home, holding the Steam lock so that servers sharing
# the volume never run it at the same time.
steamcmd() {
    (
        if ! flock -n 9; then
            log "Waiting for another server that is using SteamCMD."
            flock 9
        fi
        HOME=$STEAM_HOME "$STEAMCMD_DIR/steamcmd.sh" "$@"
    ) 9>"$STEAM_LOCK"
}

# The Steam account used for downloads: STEAM_USERNAME, or the one saved by steam-login.
steam_user() {
    if [ -n "${STEAM_USERNAME:-}" ]; then
        printf '%s' "$STEAM_USERNAME"
    elif [ -s "$STEAM_USER_FILE" ]; then
        head -n 1 "$STEAM_USER_FILE"
    fi
}

game_installed() { [ -f "$GAME_EXE" ]; }

# Steam build id of the installed game ("unknown" if SteamCMD did not install it).
game_build_id() {
    local id
    id=$(sed -n 's/^[[:space:]]*"buildid"[[:space:]]*"\([0-9]*\)".*/\1/p' \
        "$GAME_DIR/steamapps/appmanifest_$APP_ID.acf" 2>/dev/null | head -n 1)
    printf '%s' "${id:-unknown}"
}

game_running() { pgrep -f 'Planet Crafter\.exe' >/dev/null 2>&1; }

# Puts a command into the server's command inbox (see CommandInbox in the server plugin).
# The file is written under a temporary name and renamed, so the server never reads half of it.
send_command() {
    local name
    name="$(date +%s%N)-$$"
    mkdir -p "$COMMAND_INBOX"
    printf '%s\n' "$1" > "$COMMAND_INBOX/.$name.tmp"
    mv "$COMMAND_INBOX/.$name.tmp" "$COMMAND_INBOX/$name.cmd"
}
