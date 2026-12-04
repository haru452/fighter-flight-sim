# 段階 3-1: ML-Agents の確認 実装計画

**飛ばした（2026-12-04）**: 本人が「確認はできている」と判断した。記録は `docs/notes/next-steps.md` の「ML-Agents の確認」。

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** このデスクトップで ML-Agents の例題 3DBall が学習することを確かめ、版と速さを記録する。

**Architecture:** こちらのプロジェクトには何も入れない。手元の ML-Agents のリポジトリ（`../ml-agents`、4.1.0）の例題プロジェクト `../ml-agents/Project` を Unity で開き、conda の `mlagents` 環境の `mlagents-learn` で学習させる。

**Tech Stack:** Unity 6000.6.11f1、ML-Agents 4.1.0（Unity 側）、`mlagents` 1.2.0.dev0・Python 3.10.12・PyTorch 2.8.0+cpu（conda 環境 `C:\Users\haru0\miniforge3\envs\mlagents`）

**Spec:** `docs/superpowers/specs/2026-12-04-stage3-combat-design.md` の 2 章の目標 1、7 章の 1、9 章

## Global Constraints
- こちらのリポジトリ（`ml-aircraft`）の `Packages/manifest.json` と `Assets/` は変えない。
- 結果は `docs/notes/mlagents-check.md` に残す（版、1 秒あたりのステップ数、CPU・GPU、学習が進んだか）。
- ブランチは `feat/mlagents-check`（`develop` から）。

## Review Focus
1. PyTorch が CPU 版なので GPU は使われない。それで足りるか（3DBall の速さ）を記録し、GPU 版にするかは段階 4 の前に決める、と書く。
2. Unity の版（6000.6）と ML-Agents 4.1.0（6000.0 以上）の組み合わせで、例題プロジェクトが開けないことがある → 開けなければ、エラーの内容を記録して止め、本人と相談する。
3. 本人が以前ラップトップで「推論」を確かめた記憶がある → 確かめたのは推論で、このデスクトップでの学習ではない、と分けて書く。

---

### Task 1: 3DBall の学習と記録
**Files:** Create `docs/notes/mlagents-check.md`、Modify `docs/notes/next-steps.md`

- [ ] **Step 1: Python 側の版を確かめる（Claude）**
Run: `/c/Users/haru0/miniforge3/envs/mlagents/python.exe -c "import sys,torch,mlagents.trainers as t;print(sys.version.split()[0], torch.__version__, torch.cuda.is_available(), t.__version__)"`
Expected: `3.10.12 2.8.0+cpu False 1.2.0.dev0`（違えば記録する）

- [ ] **Step 2: 例題プロジェクトを開く（本人）**
Unity Hub で `C:\Users\haru0\club\class\unity\ml-agents\Project` を 6000.6.11f1 で開き、`Assets/ML-Agents/Examples/3DBall/Scenes/3DBall.unity` を開く。
Expected: エラーなく開ける（開けなければ Console のエラーを本人から受け取り、記録して止める）

- [ ] **Step 3: 学習を始める（Claude が起動、本人が Play）**
Run（`run_in_background`）: `cd /c/Users/haru0/club/class/unity/ml-agents && /c/Users/haru0/miniforge3/envs/mlagents/Scripts/mlagents-learn.exe config/ppo/3DBall.yaml --run-id=check3dball --force --results-dir="$TMP/mlagents-results"`
「Start training by pressing the Play button in the Unity Editor」が出たら、本人が Unity で Play を押す。
Expected: 数分で `Mean Reward` が上がり、100k ステップ前後で 90 以上になる。

- [ ] **Step 4: 止めて記録する**
100k ステップを越えたら（または 10 分で）本人が Play を止める。出力の `Step: N. Time Elapsed: T s` から 1 秒あたりのステップ数（N / T）を出す。
`docs/notes/mlagents-check.md` に書く: 日付、Unity・ML-Agents・`mlagents`・Python・PyTorch の版、CPU（16 スレッド）・GPU（RTX 5060 Ti、今は使っていない）、ステップ数と時間と 1 秒あたりのステップ数、最後の `Mean Reward`、学習が進んだか、以前ラップトップで確かめたのは推論だったこと、GPU 版の PyTorch にするかは段階 4 の前に決めること。

- [ ] **Step 5: next-steps を直してコミット**
`docs/notes/next-steps.md` の「ML-Agents の確認」を、結果へのリンクに直す。
```bash
git add docs/notes/mlagents-check.md docs/notes/next-steps.md
git commit -m "docs: record ML-Agents 3DBall training check on the desktop"
```
そのあと `develop` にマージする。
