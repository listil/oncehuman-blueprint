# Once Human 설계도 판별기

호버한 **튜닝 설계도** 툴팁을 화면에서 읽어, 내가 정한 필요 모듈인지 즉시 판정하는 Windows 프로그램입니다.
(창 모드 / 한국어 클라이언트, Windows 내장 OCR 사용, 단일 exe)

![Once Human 설계도 판별기 화면](docs/screenshot.png)

## 다운로드

**[⬇ OnceHumanBlueprint.exe 최신 버전 다운로드](https://github.com/listil/oncehuman-blueprint/releases/latest/download/OnceHumanBlueprint.exe)**

받은 exe 를 실행하면 됩니다. 설치는 필요 없습니다. 이전 버전과 변경 내용은 [Releases](https://github.com/listil/oncehuman-blueprint/releases) 에서 볼 수 있습니다.

> 서명되지 않은 프로그램이라 SmartScreen 경고가 뜰 수 있습니다. **추가 정보 → 실행** 을 누르면 됩니다.

## 필요 환경

- Windows 10 / 11
- Windows **한국어 OCR 팩**
  설정 → 시간 및 언어 → 언어 및 지역 → 한국어 → 언어 옵션 → *광학 문자 인식(OCR)* 설치
- .NET Framework 4.x (Windows 10/11 에 기본 포함)

## 사용법

1. `OnceHumanBlueprint.exe` 를 실행합니다. 게임이 관리자 권한이면 프로그램도 관리자 권한으로 다시 실행됩니다. (UAC 승인)
2. **필요 모듈** 탭에서 무기별로 필요한 모듈을 정합니다.
   - 칩을 클릭하면 제거, **+ 추가** 를 누르면 스타일 → 효과(크리 / 크뎀 / 약점 / 원소) 순서로 고를 수 있습니다.
3. 게임에서 설계도에 마우스를 올리고 **F8** 을 누릅니다. 결과가 화면 위쪽 오버레이와 프로그램 창에 표시됩니다.
4. **F9** 는 자동 감지 켜기/끄기입니다. 마우스를 멈추면 자동으로 판정합니다.

판정 기준: 모듈이 필요 목록에 있고, 모든 수치가 `최소 수치(%)` 이상이면 **필요**. (기본값 0 = 종류만 판정)

### 결과 카드 버튼

스캔한 모듈이 목록에 없으면 결과 카드 오른쪽 위의 **필요 목록에 추가** 로 바로 넣을 수 있고, 이미 있으면 **필요 목록에서 제거** 가 표시됩니다.

## 파일 위치

`%APPDATA%\OnceHumanBlueprint\`

| 파일 | 설명 |
|---|---|
| `config.json` | 설정과 필요 모듈 목록 (자동 저장) |
| `rules.json` | (선택) 수치 범위 / 스타일 이름 덮어쓰기. 예: `{"ranges":{"크리":[12,16]},"knownStyles":["속사","대형"]}` |
| `scan.log` | 로그 (512KB 초과 시 자동 회전) |
| `captures\` | **진단 저장** 을 켰을 때만 생기는 캡처 이미지와 OCR 원문 (최근 40건) |

화면 캡처는 기본적으로 저장하지 않습니다.

## 판독이 틀리거나 느릴 때

상단의 **진단 저장** 을 체크하고 F8 로 스캔하면, 캡처 이미지(`.png`)와 OCR 원문 · 단계별 시간(`.txt`)이 저장됩니다. **폴더** 버튼으로 바로 열 수 있습니다.
이슈를 올릴 때 두 파일을 같이 첨부해 주세요. (화면에 개인정보가 보이지 않는지 확인하세요.)

## 직접 빌드

.NET Framework 에 포함된 `csc` 만 사용합니다. 별도 SDK 는 필요 없습니다.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

결과물은 `dist\OnceHumanBlueprint.exe` 입니다.

명령줄 테스트: `OnceHumanBlueprint.exe --image 캡처.png --out 결과.txt` (설정은 건드리지 않고 이미지 한 장만 판독)

## 주의

- 화면을 읽기만 합니다. 게임 메모리 접근, 입력 조작, 게임 파일 수정은 하지 않습니다.
- 그래도 게임 약관상 외부 프로그램 사용이 허용되는지는 직접 확인하세요. 사용에 따른 책임은 사용자에게 있습니다.
- 삭제: exe 와 `%APPDATA%\OnceHumanBlueprint` 폴더를 지우면 됩니다.
