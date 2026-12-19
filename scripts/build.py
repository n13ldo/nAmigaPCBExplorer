#!/usr/bin/env python3
"""Build self-contained macOS and Linux distributions of the Avalonia app.

Requires the .NET SDK. Each package carries its own .NET runtime and a copy of
the board data folder. Windows single-file releases (WPF app) are produced by the
SingleFile publish profile instead.
"""
import argparse
import json
import os
import re
import plistlib
import shutil
import subprocess
import tarfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PROJECT = ROOT / 'AmigaPcbExplorer.Avalonia' / 'AmigaPcbExplorer.csproj'


def find_data_folder():
    for candidate in (ROOT / 'amigapcb-data', ROOT / 'nAmigaPCBExplorer' / 'amigapcb-data'):
        if (candidate / 'index.json').exists():
            return candidate
    return None
TARGETS = ('osx-arm64', 'osx-x64', 'linux-x64', 'linux-arm64')


def run(*args):
    subprocess.run([str(a) for a in args], check=True, cwd=ROOT)


def find_repo_file(name):
    """Locate LICENSE/README in the workspace or the git working tree."""
    for candidate in (ROOT / name, ROOT / 'nAmigaPCBExplorer' / name):
        if candidate.exists():
            return candidate
    return None


def project_version():
    text = PROJECT.read_text()
    match = re.search(r'<Version>([^<]+)</Version>', text)
    return match.group(1) if match else '0.0.0'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('targets', nargs='*', choices=TARGETS, default=list(TARGETS))
    parser.add_argument('--dotnet', default=os.environ.get('DOTNET', 'dotnet'))
    opts = parser.parse_args()

    version = project_version()

    for target in opts.targets:
        base = ROOT / ('Mac' if target.startswith('osx') else 'Linux')
        folder = base / f'nAmigaPCBExplorer-{target}'
        if folder.exists():
            shutil.rmtree(folder)
        folder.mkdir(parents=True)

        if target.startswith('osx'):
            app = folder / 'nAmigaPCBExplorer.app'
            contents = app / 'Contents'
            binary = contents / 'MacOS'
            resources = contents / 'Resources'
            resources.mkdir(parents=True)
            info = dict(
                CFBundleName='nAmigaPCBExplorer',
                CFBundleDisplayName='nAmigaPCBExplorer',
                CFBundleIdentifier='org.n13ldo.amigapcbexplorer',
                CFBundleVersion=version,
                CFBundleShortVersionString=version,
                CFBundleExecutable='nAmigaPCBExplorer',
                CFBundlePackageType='APPL',
                CFBundleIconFile='appicon.icns',
                LSMinimumSystemVersion='14.0',
                NSHighResolutionCapable=True)
            with (contents / 'Info.plist').open('wb') as stream:
                plistlib.dump(info, stream)
            icon = ROOT / 'AmigaPcbExplorer.Avalonia' / 'Assets' / 'appicon.icns'
            if icon.exists():
                shutil.copy2(icon, resources)
        else:
            binary = folder / 'app'

        run(opts.dotnet, 'publish', PROJECT,
            '-c', 'Release', '-r', target, '--self-contained', 'true', '-o', binary,
            '-p:PublishTrimmed=false', '-p:PublishSingleFile=false',
            '-p:UsedAvaloniaProducts=', '--nologo')

        data = find_data_folder()
        if data is None:
            raise SystemExit('amigapcb-data folder not found (needs index.json)')
        data_out = (resources / 'amigapcb-data') if target.startswith('osx') else (binary / 'amigapcb-data')
        shutil.copytree(data, data_out)

        licence = find_repo_file('LICENSE')
        if licence:
            shutil.copy2(licence, folder / 'LICENSE.txt')
        readme = find_repo_file('README.md')
        if readme:
            shutil.copy2(readme, folder / 'README.md')

        # Preserve licences/notices provided by NuGet, including native deps.
        licences = folder / 'Licenses'
        shipped = ROOT / 'Licenses'
        if shipped.exists():
            shutil.copytree(shipped, licences)
        assets = json.loads((ROOT / 'AmigaPcbExplorer.Avalonia' / 'obj' / 'project.assets.json').read_text())
        package_roots = [Path(p) for p in assets['packageFolders']]
        package_paths = [v['path'] for v in assets['libraries'].values() if v['type'] == 'package']
        for package_root in package_roots:
            directories = [package_root / p for p in package_paths]
            directories += list(package_root.glob(f'microsoft.netcore.app.runtime.{target}/*'))
            for directory in directories:
                if not directory.is_dir():
                    continue
                package_name = directory.parent.name + '-' + directory.name
                for notice in directory.iterdir():
                    if notice.is_file() and any(word in notice.name.lower()
                                                for word in ('license', 'licence', 'notice', 'copying')):
                        out = licences / package_name
                        out.mkdir(exist_ok=True)
                        shutil.copy2(notice, out / notice.name)
                for metadata in directory.glob('*.nuspec'):
                    out = licences / package_name
                    out.mkdir(exist_ok=True)
                    shutil.copy2(metadata, out / metadata.name)

        icon_png = ROOT / 'AmigaPcbExplorer.Avalonia' / 'Assets' / 'appicon.png'
        if icon_png.exists():
            shutil.copy2(icon_png, folder / 'nAmigaPCBExplorer.png')

        executable = binary / 'nAmigaPCBExplorer'
        executable.chmod(0o755)

        if target.startswith('osx'):
            if shutil.which('codesign'):
                run('codesign', '--force', '--deep', '--sign', '-', app)
            archive = base / (folder.name + '.zip')
            with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as z:
                for path in sorted(folder.rglob('*')):
                    z.write(path, path.relative_to(base))
        else:
            launcher = folder / 'nAmigaPCBExplorer'
            launcher.write_text(
                '#!/bin/sh\nAPP_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)\n'
                'exec "$APP_DIR/app/nAmigaPCBExplorer" "$@"\n')
            launcher.chmod(0o755)
            desktop = folder / 'nAmigaPCBExplorer.desktop'
            desktop.write_text(
                '[Desktop Entry]\nType=Application\nName=nAmigaPCBExplorer\n'
                'Comment=Offline Amiga PCB viewer\nExec=nAmigaPCBExplorer\n'
                'Icon=nAmigaPCBExplorer\nTerminal=false\n'
                'Categories=Development;Electronics;\n')
            archive = base / (folder.name + '.tar.gz')
            with tarfile.open(archive, 'w:gz') as tar:
                tar.add(folder, arcname=folder.name)
        print(f'Created {archive}', flush=True)


if __name__ == '__main__':
    main()