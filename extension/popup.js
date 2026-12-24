const ko = navigator.language.startsWith("ko");
chrome.runtime.sendMessage("state", s => {
  document.getElementById("s").textContent = !s?.have ? (ko ? "Midias 의 설정 › 브라우저에서 '확장 프로그램 준비' 를 누르고, 그때 열린 폴더를 다시 불러와 주세요." : "In Midias, open Settings › Browser, press “Prepare the extension”, then load the folder it opens.")
    : s.up ? (ko ? `이 PC 의 Midias 와 연결됨 · 유튜브 탭 ${s.tabs}개` : `Connected to Midias on this PC · ${s.tabs} YouTube tab(s)`) : s.tabs ? (ko ? "Midias 가 켜져 있지 않습니다." : "Midias is not running.") : (ko ? "유튜브나 유튜브 뮤직 탭을 열면 연결됩니다." : "Connects when a YouTube or YouTube Music tab is open.");
});
