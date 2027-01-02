# Midias

모든 기기의 음악을 한곳에서 보고, 조작하고, 이어 듣는 앱입니다. Windows 와 Android 에서 되고, 리눅스는 시험판이 있습니다. **[웹사이트](https://kgy9948.github.io/Midias/)** · [다운로드](../../releases/latest)

- **지금 재생**: PC 의 브라우저 탭 · 음악 앱과 폰 · 태블릿의 음악 앱에서 무엇이 나오는지 한 화면에 보입니다. 어느 기기에서든 재생 · 멈춤 · 이전/다음 · 위치 · 볼륨 · 취침 타이머를 조작합니다.
- **여기서 이어 듣기**: PC 에서 듣던 유튜브 뮤직을 폰에서 같은 초부터 이어 듣고, 거꾸로도 됩니다. 유튜브 · 스포티파이 링크도 됩니다. 받은 쪽에서 재생이 확인된 뒤에만 원래 기기를 멈춥니다.
- **MusiConnect**: 한 기기의 소리를 최대 8대에서 같은 순간에 재생합니다. 기기 시계의 차이와 Wi-Fi 의 흔들림을 계속 바로잡습니다. 소리를 보내지 않고 각자 자기 앱으로 같은 곡을 맞춰 듣는 방식도 있습니다.
- **자기 전**: 고른 기기들의 소리를 서서히 줄이다가 함께 멈춥니다. 폰 화면이 꺼져 있거나 연결이 끊겨도 각자 멈추고, 답이 없던 기기는 이름으로 알려 줍니다.
- **오늘의 줄**: 오늘 어느 기기에서 무엇을 들었는지 한 줄로 보고, 아무 곡이나 듣던 자리부터 이어 듣습니다.
- **곡 손질**: 곡마다 시작할 자리 · 넘어갈 자리를 정하거나 아예 건너뛰게 합니다. 어느 앱에서 나오든, 연결한 어느 기기에서든 적용됩니다.
- **구간 되풀이 · 갈피 · 모두 멈춤 · 밤 소리 한도**: 고른 구간만 반복하고, 듣던 자리에 메모를 꽂아 두고, 모든 기기를 한 번에 멈추고, 밤에는 볼륨이 한도를 넘지 않게 합니다.
- **이어 듣기 규칙 · 소리 기억**: 이어폰을 끼거나 뺄 때 음악을 어디로 옮길지 정해 두고, 장치마다 늘 듣던 볼륨으로 맞춥니다.
- **가사**는 같은 음원에서 한국어가 있는 버전을 우선합니다. 인터넷 검색은 기본으로 꺼져 있습니다. 다른 편곡의 원곡 가사는 시각 없이 표시합니다. Windows에서는 직접 시각을 넣을 수 있습니다.
- **가사와 컨트롤러**는 PC 설정과 Android의 재생 카드 메뉴에 있습니다. PC에서는 자막을 다른 창 위에 띄울 수 있습니다. 곡에 맞춰 가사 꾸미기는 기본으로 꺼져 있으며 곡명과 앨범의 OST, BGM, 피아노, 리믹스 등의 표시를 봅니다.
- **잠금 화면 조작** (Android): 다른 기기의 음악을 알림 · 잠금 화면 · 볼륨 단추로 다룹니다.
- **작은 플레이어 · 알림 영역 · 단축키 · CLI** (Windows)

## 시작하기
1. PC 와 폰에 Midias 를 설치하고 같은 Wi-Fi(또는 Tailscale 같은 VPN)에 연결합니다.
2. PC 의 '기기' 화면에 나온 QR 을 폰으로 찍거나 6자리 코드를 넣습니다. 한 번이면 됩니다.
3. 폰에서 '알림 접근' 을 허용하면 폰에서 나오는 음악도 보입니다. Midias 는 알림 내용을 받지 않습니다.

## 알아 둘 점
- **곡 주소**: 앱이 곡의 주소를 알려 주지 않으면 받는 기기에 유튜브 뮤직의 공식 검색 화면이 열립니다. 거기서 곡을 한 번 누르면 위치를 맞추고, 주소를 알 수 있으면 기억해 다음부터는 바로 이어집니다. PC 에서는 함께 들어 있는 브라우저 확장 프로그램을 넣으면 주소를 바로 압니다.
- **폰 화면이 꺼져 있을 때**: Android 는 앱이 뒤에서 다른 앱을 여는 것을 막습니다. '다른 앱 위에 표시' 를 허용하면 바로 열리고, 아니면 알림을 한 번 눌러야 합니다.
- **폰의 소리 보내기**: Android 10 이상에서 되고, 소리 나누기를 막아 둔 앱은 무음으로 들립니다. 보내는 폰 자신의 소리는 늦출 수 없어 가장 작게 줄여 둡니다.
- **블루투스 스피커**는 늦게 들릴 수 있습니다. 기기마다 시간을 손으로 앞당길 수 있습니다.
- 스트리밍을 내려받지 않고, 계정 · 비밀번호를 묻거나 읽지 않습니다.

## 리눅스 시험판
`.AppImage` · `.deb` · `.rpm` · `.pkg.tar.zst` · `.tar.gz` (x64 · arm64). 재생 정보는 MPRIS 로 읽고, 소리는 PipeWire 나 PulseAudio 로 다룹니다. 작은 플레이어, 전역 단축키, 가사에 시각 넣기는 아직 없습니다. 데비안 12 에서 재생 조작과 새 기능을, 우분투 20.04 · 페도라 · 아치 · openSUSE · Rocky 8 에서는 창이 열리는 것까지 확인했습니다 (x64).

## 개인 정보
음악 정보와 소리는 연결한 기기 사이에서만 오가며 암호화됩니다(P-256 · AES-256-GCM). 서버가 없습니다. 곡 손질과 갈피는 짝지은 기기끼리만 서로 맞춥니다. 들은 기록은 기기마다 자기 안에만 남고 끌 수 있으며, 짝지은 기기가 '오늘의 줄' 을 열 때만 지난 하루치를 보여 줍니다. 가사 검색을 켜면 LRCLIB에 곡명과 가수명, PC에서는 앨범과 재생 길이도 보냅니다. 새 버전은 하루에 한 번 kgy9948.github.io 와 GitHub 에서 확인하며, 설정에서 끌 수 있습니다. 앱이 없는 기기의 브라우저로 듣는 기능은 기본으로 꺼져 있고, 켜면 그 소리는 암호화되지 않습니다.

## 명령줄
`midias status · play · pause · next · seek 1:30 · volume 40 · devices · transfer <어디서> <어디로> · night 30 · today · connect start … · song start 0:12 · loop 1:05 1:20 · mark · hush · limit 30 23-7` — 모두 `--json` 을 붙일 수 있습니다. `midias help` 에 전부 있습니다.

## 빌드
- Windows: `dotnet build Midias.csproj -c Release` (.NET Framework 4.8)
- Android: `cd android && ./gradlew assembleRelease`
- 리눅스(시험판): `dotnet build linux/Midias.Linux.csproj -c Release` (.NET 10)
- 시험: `tests/unit`, `tests/flow.py`, `tests/sync.py`, `tests/perfect.py` (가짜 마이크와 흉내 낸 방), `tests/stranger.py` (같은 네트워크의 모르는 사람), `tests/night.py` (자기 전 · 규칙 · 방장), `tests/room.py`, `tests/newgui.py`, `tests/phonenight.py` (스피커로 소리를 내지 않습니다)

문의: kgy9948@naver.com · [X @daenamu_Labs](https://x.com/daenamu_Labs) · MIT License

---

# Midias (English)

See, control and hand over the music on all your devices, on Windows and Android, with a test version for Linux. **[Website](https://kgy9948.github.io/Midias/)** · [Download](../../releases/latest)

- **Now playing**: browser tabs and music apps on PCs, and music apps on phones and tablets, on one page. Play, pause, skip, seek, volume and sleep timer work from any device.
- **Continue here**: move YouTube Music from the PC to the phone at the same second, and back. YouTube and Spotify links work too. The first device pauses only after playback is confirmed on the second.
- **MusiConnect**: the sound of one device on up to 8 devices at the same moment, continuously corrected for clock drift and Wi-Fi jitter. Or every device plays its own copy and only the position is aligned.
- **Bedtime**: fades the chosen devices out and stops them together. Each one stops by itself even with the phone's screen off or without a connection, and devices that didn't answer are named.
- **Today's line**: what you heard on which device today; any song goes on from where you left off.
- **Song touch-ups**: set where a song starts and ends, or skip it for good. Works in any app and on every paired device.
- **Repeat a part, bookmarks, pause everything, night volume limit**.
- **Continue rules and usual volume**: decide where the music goes when headphones come and go, at the volume you usually use there.
- **Lyrics** prefer Korean for the same recording. Online lookup is off by default. Lyrics from other arrangements appear without timing. On Windows you can add timestamps yourself.
- **Lyrics and controls** are in desktop settings and the Android player menu. Desktop captions can stay on top. Optional lyric styling uses title and album tags such as OST, BGM, piano and remix. It is off by default.
- **Lock-screen control** (Android) with notification and volume keys for another device's music.
- **Mini player, notification area, shortcuts and CLI** (Windows)

**Good to know**: if an app doesn't reveal the song's link, the official YouTube Music search page opens on the receiving device; pick the song once. Android doesn't let apps open other apps from the background, so you either allow “display over other apps” or tap a notification. Sending a phone's sound needs Android 10, and apps that block capture stay silent. Bluetooth speakers can sound late; the timing of each device can be adjusted by hand. Midias never downloads streams and never asks for or reads accounts.

**Linux test version**: `.AppImage`, `.deb`, `.rpm`, `.pkg.tar.zst` and `.tar.gz` for x64 and arm64. Playback info comes from MPRIS, sound from PipeWire or PulseAudio. No mini player, global shortcuts or lyrics timing yet. Playback control and the new functions were tried on Debian 12; on Ubuntu 20.04, Fedora, Arch, openSUSE and Rocky 8 only that the window opens (x64).

**Privacy**: music info and sound travel only between your paired devices, encrypted (P-256, AES-256-GCM). There is no server. Touch-ups and bookmarks are shared only among paired devices. The listening history stays on each device, can be turned off, and paired devices see only the last day when you open Today's line. The internet is used only if you turn on lyrics (LRCLIB). New versions are looked up once a day at kgy9948.github.io and GitHub; you can turn that off in settings. Listening in a browser is off by default, and that sound isn't encrypted.
