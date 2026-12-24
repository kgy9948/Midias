# 변경 내역

## 0.9.5 (2026-12-25)
- 누구나 받을 수 있는 첫 버전입니다. 설정과 짝지은 기기는 그대로 이어집니다

---
- The first version anyone can download. Settings and paired devices stay as they are

## 0.9.4 (2026-12-25)
- 새 아이콘과 새 시작 애니메이션, 새 포인트 색. 설정과 연결한 기기는 그대로 이어집니다
- **업데이트한 뒤 다시 켜기** (설정 › 업데이트, 폰 포함): 끄면 새 버전으로 바꾸기만 하고 앱을 다시 열지 않습니다. 폰이 막으면 알림으로 알려 드립니다
- 켜져 있는 동안 쓰는 포트를 다른 NAMU.LABS 앱이 볼 수 있게 알려 줍니다

---
- New icon, new startup animation and a new accent colour. Your settings and paired devices stay as they are
- **Reopen after updating** (Settings › Updates, also on the phone): when off, it only installs the new version and does not open the app again. If the phone blocks it, you get a notification
- While running, Midias tells other NAMU.LABS apps on this PC which port it uses

## 0.9.3 (2026-12-24)
- **실험실에 MusiConnect '완벽한 싱크' 가 생겼습니다.** (설정 › 실험실, 기본 꺼짐) 기기마다 짧은 소리를 몇 번 내고 마이크로 들어서 늦는 만큼을 재고 맞춥니다. 맞춘 뒤 한 번 더 재서 남은 차이를 보여 줍니다. 20초쯤 걸립니다
- 맞춘 값을 출력 장치마다 따로 기억합니다. 블루투스 스피커와 이어폰을 바꿔 가며 써도 다시 잴 필요가 없습니다
- 1 ms 씩 옮기는 − + 단추와, 모든 기기가 같은 순간에 내는 딸깍 소리로 귀로도 맞출 수 있습니다. 함께 듣는 폰이나 PC 에서도 자기 소리를 옮길 수 있습니다
- 원하면 듣는 동안 마이크로 계속 다시 재서, 어긋나면 음 높이가 달라지지 않을 만큼 천천히 옮깁니다. 음악보다 훨씬 작은 신호를 섞어서 재고, 녹음은 저장하지도 보내지도 않습니다
- 폰의 마이크로도 잴 수 있습니다. 폰에서도 '완벽한 싱크' 를 켜고 Midias 를 화면에 띄워 두어야 합니다
- 각자 자기 앱(유튜브 뮤직 · 스포티파이)으로 재생하는 방식은 앱이 재생 · 멈춤 · 위치만 받아 줘서 지금처럼 20~50 ms 까지만 맞습니다
- 재는 동안 다른 기기의 음악이 먼저 다시 나와 방해하던 문제, 크게 옮길 때 소리가 끊겨 들리던 문제를 고쳤습니다
- **명령줄과 앱이 같은 순간에 켜지면 포트가 밀리고 연결한 기기를 잃을 수 있던 문제를 고쳤습니다.** 기기 목록을 저장하는 도중에 꺼져도 목록이 사라지지 않습니다
- 폰: 함께 듣는 동안 MusiConnect 화면의 오차 · 볼륨 · 기기 목록이 처음 모습에서 멈춰 있던 것을 고쳤습니다
- 명령줄: `midias connect offset +1 --device <기기>` · `midias connect clicks on|off` · `midias connect watch [off]`. `connect` 의 `--device` 가 듣지 않던 것도 고쳤습니다

---
- **New in Labs: "Perfect sync" for MusiConnect** (Settings › Labs, off by default). Each device plays a few short beeps, a microphone hears how late they are, and Midias corrects it. It then measures once more and shows what is left. Takes about 20 seconds
- The correction is remembered for each output, so you can switch between a Bluetooth speaker and headphones without measuring again
- − and + buttons move a device by 1 ms, and a click played by every device at the same moment lets you check by ear. Phones and PCs that listen along can move their own sound too
- If you like, Midias keeps measuring while you listen and moves a drifting device back too slowly to change the pitch audibly. It mixes in a signal far quieter than the music; recordings are never saved or sent
- A phone's microphone works too. Turn on "Perfect sync" on the phone as well and keep Midias on its screen
- When each device plays its own app (YouTube Music, Spotify), 20–50 ms remains the limit, because those apps only accept play, pause and seek
- Fixed music returning too early on some devices during a measurement, and an audible cut when a device was moved a lot
- **Fixed: starting the app and a command at the same moment could shift the port and lose paired devices.** The device list also survives a power cut while it is being saved
- Phone: the MusiConnect page no longer freezes while listening along; the offset, volume and device list keep updating
- Command line: `midias connect offset +1 --device <device>` · `midias connect clicks on|off` · `midias connect watch [off]`. `--device` now works with `connect`

## 0.9.2 (2026-12-24)
- **가사가 가끔 어긋나던 문제를 고쳤습니다.** 멈췄다가 다시 재생하면 멈춰 있던 시간만큼 가사가 앞서가고, 곡이 바뀔 때 앞 곡의 위치가 잠깐 붙던 것이 원인이었습니다. 배속 재생과 초 단위로만 위치를 알려 주는 앱도 맞춥니다
- MusiConnect 로 함께 듣는 동안에는 실제로 들리는 때에 맞춰 가사와 재생 위치를 보여 줍니다. 모든 기기를 0.9.2 로 올려야 합니다
- **가사 창 아래에서 싱크를 0.1초씩 맞출 수 있습니다.** 이 곡만, 또는 지금 듣는 장치의 모든 곡에 적용하고 기억합니다. 블루투스 장치는 처음에 0.15초 늦게 시작합니다
- 음원 길이가 다른 버전(라이브 · 뮤직비디오)의 가사를 덜 고르고, 고른 경우 알려 줍니다. 가사 창의 ⋯ 에서 다른 버전을 고를 수 있습니다
- 확장 프로그램: 광고가 나오거나 영상을 불러오는 동안에는 위치를 멈춥니다. 새 확장 프로그램은 설정 › 브라우저에서 다시 준비해 주세요
- 명령줄: `midias lyrics` · `midias lyrics show` · `midias lyrics offset +200 [--output]`

---
- **Fixed lyrics drifting out of sync now and then.** After pausing and playing again, lyrics ran ahead by the length of the pause, and a new song briefly kept the old song's position. Changed playback speed and apps that only report whole seconds are handled too
- During MusiConnect, lyrics and position follow what you actually hear. All devices need 0.9.2
- **Adjust the sync in 0.1 s steps at the bottom of the lyrics window**, for this song or for every song on the current output device; it's remembered. Bluetooth devices start at 0.15 s later
- Lyrics of a version with a different length (live, music video) are picked less often, and you're told when they are. Choose another version under ⋯ in the lyrics window
- Extension: the position stands still during ads and while the video loads. Prepare the extension again in Settings › Browser to get the new one
- Command line: `midias lyrics` · `midias lyrics show` · `midias lyrics offset +200 [--output]`

## 0.9.1 (2026-12-24)
- **기기 연결 코드가 계속 바뀌던 문제를 고쳤습니다.** '기기' 화면을 여는 동안 코드와 QR 이 0.5초마다 새로 만들어져 연결할 수 없었습니다. 이제 화면을 보는 동안 그대로이고, 기기를 연결했을 때 · 코드를 다섯 번 틀렸을 때 · '새 코드' 를 눌렀을 때만 바뀝니다
- 코드를 틀리면 남은 횟수를, 막히면 남은 시간을 알려 줍니다. 막힌 동안에도 QR 로는 연결됩니다
- 코드를 확인하는 방식을 더 안전한 것(SPAKE2)으로 바꿨습니다. 코드로 새로 연결하려면 두 기기 모두 0.9.1 이어야 합니다. 이미 연결한 기기와 QR 연결은 0.9.0 과도 됩니다
- 폰: 코드를 보여 주는 동안 화면이 꺼지지 않고, 잠깐 다른 앱에 다녀와도 코드가 그대로입니다

---
- **Fixed the pairing code that kept changing.** While the Devices page was open, the code and QR were renewed twice a second, so pairing was impossible. They now stay the same while you look at them and change only after a device is paired, after five wrong codes, or when you press "New code"
- A wrong code tells how many tries are left, and a pause tells how long it lasts. The QR code works during a pause
- Codes are now checked in a safer way (SPAKE2). To pair by code, both devices need 0.9.1. Devices already paired, and pairing by QR, also work with 0.9.0
- Phone: the screen stays on while the code is shown, and the code survives a short visit to another app

## 0.9.0 (2026-12-24) — 첫 시험판 · First test version
- **지금 재생**: 연결한 모든 PC · 폰 · 태블릿의 음악을 한 화면에서 보고 조작합니다
- **여기서 이어 듣기**: 유튜브 뮤직 · 유튜브 · 스포티파이 곡을 다른 기기에서 같은 위치부터 이어 듣습니다
- **MusiConnect**: PC 나 Android 의 소리를 여러 기기에서 같은 순간에 재생하거나, 각자 자기 앱으로 같은 곡을 맞춰 듣습니다
- **Android**: 다른 기기의 음악을 알림과 잠금 화면에서 조작합니다
- **안전한 연결**: 6자리 코드는 한 번 쓰면 바뀌고, 다섯 번 틀리면 1분 쉽니다. 연결하지 않은 기기는 음악 정보를 볼 수 없습니다
- 시험판은 새 버전을 스스로 확인하지 않습니다
- 아직 시험이 덜 된 것: 진짜 유튜브 뮤직 · 스포티파이 앱, 브라우저 확장 프로그램, 블루투스 스피커, 마이크로 시간 맞추기, 브라우저로 듣기, 가사

---
- **Now playing**: see and control the music of every connected PC, phone and tablet on one page
- **Continue here**: move YouTube Music, YouTube and Spotify songs to another device at the same position
- **MusiConnect**: play the sound of a PC or Android device on several devices at the same moment, or let each play its own copy
- **Android**: control another device's music from the notification and lock screen
- **Safe pairing**: the 6-digit code changes after every use and five wrong tries pause pairing for a minute. Devices you haven't paired can't see your music
- Test versions don't look for updates by themselves
- Barely tested so far: the real YouTube Music and Spotify apps, the browser extension, Bluetooth speakers, aligning by microphone, listening in a browser, lyrics
