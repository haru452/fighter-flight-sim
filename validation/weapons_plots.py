"""Plots for docs/validation/weapons.md from the CLI's --weapons-report CSVs.

usage:
  dotnet run --project headless/FlightCore.Cli -- --weapons-report out/weapons
  python validation/weapons_plots.py out/weapons docs/validation/img/weapons

writes <prefix>_straight.png (speed, Mach, range against time at 3000 m and 9000 m, with the thrust steps),
<prefix>_turn.png (speed lost in a steady 20 G turn after burnout) and <prefix>_pn.png (proportional
navigation example: lateral acceleration and range to go) and <prefix>_flares.png (fraction of targets that
survive, the missile not ending in a hit, against when the target drops its flares, from behind and head-on).
"""
import argparse
import sys
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402
import pandas as pd  # noqa: E402


def plot_straight(src: Path, out: Path) -> None:
    fig, axes = plt.subplots(3, 1, figsize=(8, 9), sharex=True)
    for alt, color in ((3000, "tab:blue"), (9000, "tab:orange")):
        df = pd.read_csv(src / f"missile_straight_{alt}.csv")
        label = f"{alt} m"
        axes[0].plot(df["t"], df["speed"], color=color, label=label)
        axes[1].plot(df["t"], df["mach"], color=color, label=label)
        axes[2].plot(df["t"], df["x"] / 1000.0, color=color, label=label)
    for t in (2.0, 6.0):
        for ax in axes:
            ax.axvline(t, color="grey", lw=0.8, ls=":")
    axes[0].set_ylabel("speed (m/s)")
    axes[1].set_ylabel("Mach")
    axes[2].set_ylabel("distance flown (km)")
    axes[2].set_xlabel("time from launch (s)   dotted: boost ends (2 s), sustain ends (6 s)")
    axes[0].set_title("Missile launched level at 250 m/s, held level")
    for ax in axes:
        ax.grid(True, alpha=0.3)
        ax.legend()
    fig.tight_layout()
    fig.savefig(out, dpi=110)
    plt.close(fig)


def plot_turn(src: Path, out: Path) -> None:
    df = pd.read_csv(src / "missile_turn_20g.csv")
    fig, ax = plt.subplots(figsize=(8, 4.5))
    ax.plot(df["t"], df["speed_straight"], label="straight")
    ax.plot(df["t"], df["speed_turn"], label="20 G level turn from 6 s")
    ax.axvline(6.0, color="grey", lw=0.8, ls=":")
    ax.set_xlabel("time from launch (s)")
    ax.set_ylabel("speed (m/s)")
    ax.set_title("Speed lost to induced drag in a hard turn (3000 m)")
    ax.grid(True, alpha=0.3)
    ax.legend()
    fig.tight_layout()
    fig.savefig(out, dpi=110)
    plt.close(fig)


def plot_pn(src: Path, out: Path) -> None:
    df = pd.read_csv(src / "pn_example.csv")
    fig, axes = plt.subplots(2, 1, figsize=(8, 6), sharex=True)
    axes[0].plot(df["t"], df["accel_g"])
    axes[0].axhline(6.0, color="grey", lw=0.8, ls="--", label="N/(N-2) x 3 G = 6 G")
    axes[0].set_ylabel("missile lateral accel (G)")
    axes[0].legend()
    axes[1].plot(df["t"], df["range"] / 1000.0)
    axes[1].set_ylabel("range (km)")
    axes[1].set_xlabel("time (s)")
    axes[0].set_title(f"PN, N = 4, against a 3 G target (miss {df['range'].iloc[-1]:.2g} m)")
    for ax in axes:
        ax.grid(True, alpha=0.3)
    fig.tight_layout()
    fig.savefig(out, dpi=110)
    plt.close(fig)


def plot_flares(src: Path, out: Path) -> None:
    df = pd.read_csv(src / "flare_timing.csv")
    fig, ax = plt.subplots(figsize=(8, 4.5))
    ax.plot(df["flare_tgo_s"], df["survive_rear"] * 100.0, marker="o", label="break + flares, missile from behind")
    ax.plot(df["flare_tgo_s"], df["survive_head"] * 100.0, marker="s", label="break + flares, missile head-on")
    ax.plot(df["flare_tgo_s"], df["survive_rear_break_only"] * 100.0, color="grey", ls="--",
            label="break only (from behind)")
    ax.set_xlabel("flares dropped this long before impact (s)")
    ax.set_ylabel("targets surviving (%)")
    ax.set_ylim(-5, 105)
    ax.set_title("When to drop flares (one press, 4 G break 1.5 s before impact, 200 seeds)")
    ax.grid(True, alpha=0.3)
    ax.legend()
    fig.tight_layout()
    fig.savefig(out, dpi=110)
    plt.close(fig)


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("src", type=Path, help="folder with the --weapons-report CSVs")
    ap.add_argument("prefix", help="output path prefix, e.g. docs/validation/img/weapons")
    a = ap.parse_args(argv)
    prefix = Path(a.prefix)
    prefix.parent.mkdir(parents=True, exist_ok=True)
    plot_straight(a.src, Path(f"{prefix}_straight.png"))
    plot_turn(a.src, Path(f"{prefix}_turn.png"))
    plot_pn(a.src, Path(f"{prefix}_pn.png"))
    plot_flares(a.src, Path(f"{prefix}_flares.png"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
