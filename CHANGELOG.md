# 변경 내역

## 0.13.3
- 시각이 없는 가사 끝의 빈 줄을 제외하고 마지막 가사에서 스크롤이 멈추도록 수정했습니다. 창 크기를 바꿔도 새 범위에 맞춥니다.

---

- Stop scrolling at the last nonblank lyric in untimed songs and clamp the offset before painting after a resize.

## 0.13.2
- 일반 곡은 현재 줄과 앞뒤 줄의 글자 크기를 통일했습니다. 밈과 페르소나 전용 디자인은 유지합니다.
- Windows 가사 창과 자막에서 휠로 앞뒤 가사를 읽습니다. 시각이 있는 가사는 7초 뒤 또는 Home 키로 현재 줄로 돌아갑니다. 자막 확대와 축소는 Ctrl과 휠로 합니다.

---

- Keep regular lyric lines at one size. Meme and Persona designs retain their emphasis.
- Scroll Windows lyrics and captions with the wheel. Timed lyrics resume following after seven seconds or Home. Ctrl+wheel zooms captions.

## 0.13.1
- Windows 가사 창에서 곡 수동 검색을 눌러 제목과 가수를 고치고 검색처별 후보를 직접 선택할 수 있습니다.
- 일본어·한국어·중국어와 로마자가 섞인 영상 제목에서 가수와 곡명을 구분합니다. 길이가 크게 다른 같은 곡은 시각 없이 표시합니다.
- 다중 검색을 켜면 LRCLIB와 Karalyr, lyrics.ovh를 함께 확인합니다. 인터넷 검색이 켜져 있어야 합니다.
- 페르소나 3·4·5의 가사 디자인을 구분합니다. Windows에서는 가사 메뉴에서 직접 선택할 수도 있습니다.
- 포탈 2 엔딩곡은 제목과 재생 길이를 비교해 다른 아티스트 표기로도 찾습니다.

---

- Search by title and optional artist in the Windows lyrics window and select a result by source.
- Separate mixed-script artist credits from video titles and avoid mismatched timestamps for longer videos.
- Optional multi-source search compares LRCLIB, Karalyr and lyrics.ovh with online lookup enabled.
- Separate lyric designs for Persona 3, 4 and 5 with manual selection on Windows.
- Match alternate credits for the Portal 2 ending theme using title and duration.

## 0.13.0
- 설정에서 ‘곡에 맞춰 가사 꾸미기’를 켜면 곡명, 가수, 앨범에 따라 가사와 컨트롤러 디자인이 바뀝니다. 기본은 꺼짐입니다.
- Windows에서 가사 메뉴나 자막 창 오른쪽 클릭 → 이 곡의 디자인으로 직접 고를 수 있습니다. 일부 밈 음악은 앱에 포함된 목록으로 인식합니다.

---

- Optional track designs use title, artist and album metadata to style lyrics and controllers. Off by default.
- Windows supports per-track overrides in the lyrics or caption menu. Selected meme tracks are matched locally.

## 0.12.1
- 자막 메뉴를 닫을 때 발생할 수 있는 오류를 수정했습니다. 한글과 영문으로 병기된 곡명과 가수명을 비교하고 가사 메뉴에서 벅스 검색을 열 수 있습니다.

---

- Defer caption menu disposal, compare bilingual Korean metadata and offer a browser search on Bugs.

## 0.12.0
- 가사 검색에서 같은 음원의 한국어 가사를 우선합니다. 가수 이름이 Release처럼 잘못 잡히면 곡명과 재생 길이를 비교합니다. 다른 편곡의 가사는 자동 넘김 없이 참고할 수 있습니다.
- 설정에서 글꼴과 강조색을 고릅니다. 곡명과 앨범에 맞춘 가사 꾸미기는 처음에 꺼져 있습니다.
- 가사만 보기, 최소 정보, 컨트롤러와 PC용 데스크톱 자막을 추가했습니다.

---

- Prefer Korean lyrics for matching recordings. When the artist is a placeholder, compare title and duration. Lyrics from a different arrangement are shown without auto-scroll.
- Pick a font and accent colour. Optional styling based on track and album tags starts off.
- Added lyrics, minimal and controller views, plus desktop captions.

## 0.11.0 (2027-01-01)
예전 버전의 기기와 그대로 함께 쓸 수 있습니다. 새 기능은 두 기기 모두 0.11 이어야 서로 맞춰집니다
- **곡 손질** (재생 카드의 더 보기): 노래 앞의 긴 인사말이나 끝의 침묵을 건너뛰고, 듣고 싶지 않은 곡은 나올 때마다 넘깁니다. 유튜브 뮤직 · 스포티파이 · 내 파일 등 어느 앱에서 나오든 적용되고, 연결한 기기끼리 저절로 맞춰집니다. 길이가 다른 음원에는 적용하지 않고, 앞으로 되돌려 들으면 그대로 둡니다
- **구간 되풀이**: 고른 구간만 계속 재생합니다. 폰에서 PC 의 음악에 걸 수도 있습니다. 악기 연습이나 가사 외울 때 쓰세요
- **갈피**: 듣던 자리에 메모와 함께 꽂아 두고, 나중에 어느 기기에서든 그 자리부터 이어 듣습니다
- **모두 멈춤**: 모든 기기의 음악을 한 번에 멈추고, 그때 나오던 것만 다시 재생합니다
- **밤 소리 한도** (설정): 정한 시간에는 볼륨이 한도를 넘지 않습니다. 넘으면 서서히 낮춥니다
- **내 음악 파일이 곡 사이에서 끊기지 않습니다.** mp3 는 곡마다 0.06초, m4a 는 0.03초 비던 것을 없앴고, 44.1 kHz wav · flac 의 이음매에서 나던 작은 '틱' 소리를 고쳤습니다 (PC)
- **.opus 파일을 Windows 코덱 없이 재생**하고, 제목과 앨범 그림도 읽습니다 (PC)
- **리눅스 시험판**이 나왔습니다 (x64 · arm64). 재생 정보와 조작, 이어 듣기, MusiConnect 가 Windows · 폰과 함께 됩니다. 실제 노트북에서는 아직 써 보지 못했습니다
- 누가 연결을 한꺼번에 몰아쳐도 내 기기가 먼저 밀려나지 않게, 새 연결을 온 차례대로 셉니다. 폰에서는 누가 200개를 잇달아 열고 붙잡고 있어도 다른 기기가 바로 들어오는 것을 에뮬레이터에서 확인했습니다 (0.10.3 까지는 들어오지 못했습니다)
- 명령줄: `midias song` · `songs` · `loop` · `mark` · `marks` · `hush` · `limit`

---
Works together with older versions as before; the new functions sync only between devices on 0.11
- **Song touch-ups** (⋯ menu of a player card): skip a long spoken intro or silence at the end, and never hear certain songs again. They work in any app, such as YouTube Music, Spotify or your own files, and paired devices share them by themselves. Versions of a different length are left alone, and moving back to the beginning is respected
- **Repeat a part**: plays only the chosen part over and over, also on another device, for practising or learning lyrics
- **Bookmarks**: mark the spot you're at with a note, and go on from there later on any device
- **Pause everything**: one button pauses all devices, and the same ones can play again
- **Night volume limit** (Settings): during set hours the volume stays under a limit and goes down gradually if it is above
- **Your own files play without gaps between songs.** mp3 files left 0.06 s and m4a files 0.03 s of silence between songs; 44.1 kHz wav and flac files made a small tick at the seam (PC)
- **.opus files play without a Windows codec**, including title and album art (PC)
- **A Linux test version** is here (x64, arm64): playback info and control, moving music between devices and MusiConnect work with Windows and phones. It hasn't been tried on a real laptop yet
- New connections are counted in the order they arrive, so a burst of them no longer pushes out your own device first. On the phone, other devices still got in at once while somebody opened 200 connections in a row and kept them busy (checked on an emulator; up to 0.10.3 they were shut out)
- Command line: `midias song` · `songs` · `loop` · `mark` · `marks` · `hush` · `limit`

## 0.10.4 (2027-01-01)
보안을 고친 버전입니다. 모든 기기에서 업데이트해 주세요. 예전 버전 기기와 그대로 함께 쓸 수 있습니다
- **연결하지 않은 사람이 Midias 를 끌 수 있던 문제를 고쳤습니다.** MusiConnect 에서 '브라우저로도 듣기' 를 켜 둔 동안, 같은 네트워크의 누군가가 일부러 만든 메시지를 보내면 프로그램이 꺼졌습니다 (PC)
- **말없이 매달린 연결이 다른 기기를 막지 못합니다.** 한 사람이 연결을 잔뜩 열어 두면 내 폰과 PC 가 서로 다시 연결하거나 새로 짝지을 수 없었습니다. 이제 오래된 것부터 내보내고, 누구인지 밝히지 않는 연결은 20초 뒤에 끊습니다
- 짝지은 기기인 척하는 찾기 신호가 진짜 주소를 밀어내지 못합니다
- 펼치면 엄청나게 커지는 앨범 그림과 머리글이 이상한 음악 파일을 열지 않습니다
- 앱 안의 업데이트는 릴리스에 적힌 SHA-256 과 같은 파일만 설치합니다 (PC). 폰은 지금처럼 서명까지 확인하고, 이 앱의 릴리스 주소에서만 받습니다

---
A security update. Please update on all your devices. It works together with older versions as before
- **Someone who isn't paired could end Midias.** While "listen in a browser" was on in MusiConnect, a specially made message from the same network closed the program (PC)
- **Silent connections no longer shut out your devices.** One person holding many connections open could keep your phone and PC from reconnecting or pairing. Now the oldest ones are sent away, and a connection that doesn't say who it is ends after 20 seconds
- Search signals pretending to be a paired device no longer push out its real address
- Album art that unfolds to an enormous size and music files with nonsensical headers are not opened
- The in-app update installs only a file that matches the SHA-256 in the release (PC). Phones keep checking the signature and now download only from this app's release address

## 0.10.3 (2026-12-26)
- **Android 0.10.3**: 앱을 켜면 Google 의 'Android 개발자 확인' 제도를 알려 주는 안내가 나옵니다. 이번만 닫기 · 다음 업데이트까지 닫기 · 평생 보지 않기 중에서 고르고, 설정에서 다시 볼 수 있습니다
- PC 는 버전 번호만 바뀌었습니다

---
- **Android 0.10.3**: A notice about Google's Android developer verification appears when the app opens. Close it once, until the next update or for good; Settings can bring it back
- PC: only the version number changed

## 0.10.2 (2026-12-25)
매일 쓰는 길을 처음부터 다시 걸어 보며 찾은 문제들을 고쳤습니다. 0.10.x · 0.9.x 기기와 그대로 함께 쓸 수 있습니다
- **mp3 와 flac 에서 자리를 옮기면 1~4초 빗나가던 것을 고쳤습니다.** 내 음악 파일을 옮겨 듣거나 이어 들을 때 가사가 어긋나던 까닭입니다. 길이가 틀리게 보이던 mp3 도 맞게 나옵니다 (PC)
- **테마나 언어를 바꾼 뒤에는 Midias 를 다시 켜도 창이 열리지 않던 것**을 고쳤습니다 (PC)
- **Wi-Fi 가 잠깐 끊긴 기기가 MusiConnect 로 저절로 돌아옵니다.** 스스로 나간 기기는 다시 부르지 않습니다
- 창을 닫아 둔 동안 다른 데서 볼륨을 바꾸면, 단축키와 `midias volume +5` 가 옛 볼륨에서 더해 갑자기 커질 수 있던 것을 고쳤습니다. '늘 듣던 볼륨' 도 옛 값으로 배우지 않습니다 (PC)
- 내 음악 파일: 열 수 없는 폴더가 하나 섞여 있으면 전체가 '음악 파일이 없습니다' 로 나오던 것, 큰 폴더는 제목을 다 읽을 때까지 재생이 시작되지 않던 것, 곡이 많으면 앨범 그림이 사라지던 것을 고쳤습니다. 재생할 수 없는 파일은 이름을 알려 주고 건너뜁니다 (PC)
- 섞어 듣기는 모든 곡이 한 번씩 나온 뒤에 되풀이하고, '이전 곡' 은 정말 바로 전에 들은 곡으로 갑니다. 재생 목록에서 오른쪽 클릭으로 차례를 바꿀 수 있습니다 (PC)
- `midias play 파일` 이 듣던 곡을 계속 틀지 않고 그 파일을 재생합니다 (PC)
- MusiConnect 화면에서 고른 파일과 방식이, 다른 기기가 연결되거나 끊길 때 처음으로 돌아가던 것을 고쳤습니다 (PC)
- 설정 · 짝지은 기기 · 기억한 곡 파일이 깨져도 바로 전에 저장한 것으로 이어 갑니다. 저장 도중에 전원이 나가도 옛것이 남습니다 (PC)
- 예전 방식으로 저장된 한국어 · 일본어 가사 파일과 mp3 태그의 글자가 깨지지 않습니다. 가사에 시각을 넣다가 앱을 꺼도 이어서 할 수 있습니다 (PC)
- 응답하지 않는 음악 앱 하나 때문에 모든 재생 정보가 멈추던 것, 로그온 직후에 켜지면 음악을 끝까지 못 보던 것을 막았습니다 (PC)
- 이름에 & 가 있는 곡과 기기가 메뉴와 화면에 그대로 보이고, 알림 영역의 곡 이름이 창을 닫아 둔 동안에도 바뀝니다 (PC)
- **폰으로 함께 듣다가 이어폰을 빼면 폰 스피커로 이어지지 않고 소리를 멈춥니다.** '다시 듣기' 를 누르면 이어집니다 (Android)
- 폰의 알림을 막아 두면 이어 듣기를 부탁한 쪽이 2분 동안 기다리던 것을, 바로 까닭을 알려 주게 했습니다 (Android)
- 폰을 돌려도 열어 둔 창과 쓰던 글이 사라지지 않습니다 (Android)
- 이어 듣기를 누르는 사이에 그 재생이 사라졌으면, 다른 곡을 대신 옮기지 않고 알려 줍니다

---
Fixes found by walking through everyday use again from the start. Works together with 0.10.x and 0.9.x devices as before
- **Seeking in mp3 and flac files no longer lands 1–4 seconds beside the shown position**, which put lyrics out of step after a jump or a hand-over. mp3 files that showed a wrong length are right now, too (PC)
- **Starting Midias again opens its window even after you changed the theme or language** (PC)
- **A device that loses Wi-Fi for a moment comes back into MusiConnect by itself.** Devices that left on purpose are not called again
- If the volume was changed elsewhere while the window was closed, the shortcuts and `midias volume +5` could start from the old volume and get loud suddenly. "Usual volume" no longer learns from old values either (PC)
- Own music files: one folder that can't be opened no longer makes the whole choice "no music files", big folders start playing right away instead of after reading every title, and album art stays with long lists. Files that can't be played are named and skipped (PC)
- Shuffle repeats only after every song was played once, and "previous" goes to the song you really heard before. Right-click the play list to change its order (PC)
- `midias play <file>` plays that file instead of going on with the current song (PC)
- The files and the way you picked on the MusiConnect page stay when another device connects or disconnects (PC)
- If the settings, paired devices or remembered songs file is damaged, Midias goes on with the one saved before. A power cut while saving leaves the old one intact (PC)
- Lyrics files and mp3 tags in old Korean and Japanese encodings are readable. Timing lyrics can be continued after closing the app (PC)
- One music app that doesn't answer no longer freezes all playback info, and Midias sees your music even if it starts right after signing in (PC)
- Songs and devices with & in their name are shown as they are, and the song in the notification area keeps updating while the window is closed (PC)
- **When headphones come off while a phone is listening along, the sound stops instead of going on through the phone's speaker.** Tap "Listen again" to go on (Android)
- If a phone's notifications are blocked, the device asking to continue there is told right away instead of waiting two minutes (Android)
- Turning the phone no longer closes an open dialog or loses what you typed (Android)
- If the playback you wanted to move is gone by then, Midias says so instead of moving a different song

## 0.10.1 (2026-12-25)
- 창을 최대화 · 최소화했다가 돌아올 때마다 높이가 늘어 아래쪽이 화면 밖으로 밀리던 문제를 고쳤습니다 (PC)
- 앱 안에서 업데이트하면 지금 쓰는 Midias 가 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다 (PC)

---
- The window no longer grows each time it returns from maximised or minimised, which pushed its lower part off the screen (PC)
- Updating from inside the app now replaces the Midias you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old (PC)

## 0.10.0 (2026-12-25)
- **자기 전** ('지금 재생' 위쪽, 폰 포함): 고른 기기들의 소리를 서서히 줄이다가 함께 멈춥니다. 시간은 기기마다 스스로 재기 때문에 폰 화면이 꺼져 있거나 도중에 연결이 끊겨도 멈춥니다. 답이 없던 기기는 이름으로 알려 주고, 다시 연결되면 남은 시간으로 부탁합니다. 줄어드는 동안 볼륨을 올리면 모두 10분 미루고, 멈춘 뒤 볼륨은 원래대로 돌려 놓습니다
- **오늘의 줄**: 오늘과 어제 어느 기기에서 무엇을 들었는지 한 줄로 보고, 아무 곡이나 듣던 자리부터 이어 듣습니다. 폰도 이제 들은 곡을 자기 안에만 남깁니다 (설정에서 끌 수 있음). 밖에서 폰으로 들은 것도 다시 연결되면 PC 에 보입니다
- **기기별 소리 기억**: 스피커와 이어폰마다, 낮과 밤을 나눠 늘 듣던 볼륨을 기억했다가 음악이 넘어올 때 그 소리로 맞춥니다. 크게 할 때는 천천히 올립니다
- **이어 듣기 규칙** (설정): '이 헤드폰으로 듣기 시작하면 폰의 음악 가져오기', '이어폰을 빼면 거실 태블릿으로 보내기' 처럼 정해 둡니다. 옮긴 까닭을 보여 주고 2분 동안 되돌릴 수 있습니다
- **가사 자리 맞추기** (PC): 시각이 없는 가사에 줄이 들릴 때마다 Space 를 눌러 시각을 넣고, 어긋난 가사는 들리는 줄을 오른쪽 클릭해서 한 번에 맞춥니다. 원래 가사 파일은 고치지 않습니다
- **함께 듣기 방장**: MusiConnect 에서 한 사람에게 재생 조작과 신청 곡을 맡깁니다. 초대로 온 손님에게도 맡길 수 있고, 주인이 언제든 되찾습니다
- **실험실 (PC, 기본 꺼짐)**: '방 소리 맞추기' 는 마이크를 둔 자리에서 기기들이 비슷한 크기로 들리게 볼륨을 고릅니다. '곡 사이 빈틈 없애기' 는 내 음악 파일을 들을 때 앞뒤의 무음을 건너뜁니다
- 내 음악 파일의 곡이 바뀔 때 아주 짧게 비던 소리를 없앴습니다. 다른 MusiConnect 를 듣고 있던 기기에서도 취침 타이머가 소리를 멈춥니다
- 0.9.x 기기와는 그대로 함께 쓸 수 있습니다. '자기 전' 은 그 기기의 취침 타이머로 부탁하고, 방장은 0.10.0 기기에만 맡길 수 있습니다
- 명령줄: `midias night 30 --fade 180` · `night status | more | off` · `today` · `today continue <번호>` · `rules` · `volumes` · `connect dj <기기>` · `connect even`

---
- **Bedtime** (top of "Now playing", also on the phone): fades the chosen devices out and stops them together. Each device keeps its own clock, so it stops even with the phone's screen off or after losing the connection. Devices that didn't answer are named, and asked with the time that is left once they're back. Turn the volume up during the fade and all of them wait 10 more minutes; the volume goes back to normal after stopping
- **Today's line**: what you heard on which device today and yesterday, and any song goes on from where you left off. Phones now keep a history too, only on the phone itself (can be turned off). What you heard on the go shows up on the PC when the phone is back
- **Usual volume**: remembers the volume you listen at for each speaker and headphones, day and night apart, and uses it when music moves there. Raising is gradual
- **Continue rules** (Settings): such as "when listening starts on these headphones, take over from the phone" or "when they're unplugged, send it to the living room tablet". Midias shows why the music moved and lets you undo it for 2 minutes
- **Aligning lyrics** (PC): press Space as each line starts to time lyrics that have no times, or right-click the line you hear to line up lyrics that are off. Your own lyrics files are never changed
- **DJ for MusiConnect**: put one person in charge of playback and requests, invited guests included. The host can take it back at any time
- **Labs (PC, off by default)**: "Even out the room" sets the volumes so that devices sound about equally loud where the microphone is. "No gaps between songs" skips silence at the start and end of your own music files
- Removed the very short gap between your own music files. The sleep timer now also stops a device that listens along in someone else's MusiConnect
- Works together with 0.9.x devices as before. Bedtime uses their sleep timer, and only 0.10.0 devices can be the DJ
- Command line: `midias night 30 --fade 180` · `night status | more | off` · `today` · `today continue <no.>` · `rules` · `volumes` · `connect dj <device>` · `connect even`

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
