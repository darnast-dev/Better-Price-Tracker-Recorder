"""Build the Windows recorder and its installer. No network access required."""
from pathlib import Path
import argparse
import hashlib
import os
import re
import subprocess

os.chdir(Path(__file__).resolve().parents[1])
args = argparse.ArgumentParser()
args.add_argument('--build', action='store_true', help='Compile, test and package before checking files.')
options = args.parse_args()
src = Path('companion/BetterPriceTracker')
out = Path('dist')
out.mkdir(exist_ok=True)
exe = out / 'BPTRecorder.exe'
version = '3.0.0'
name = f'Better-Price-Tracker-Recorder-{version}-Setup.msi'
if not __debug__:
    raise SystemExit('Run without -O to keep all checks enabled.')
if options.build:
    guide = (src / 'README.txt').read_text(encoding='utf-8')
    if Path('LICENSE').read_text(encoding='utf-8').strip() not in guide:
        raise SystemExit('The installed guide must include the MIT notice.')
    csc = Path(os.environ['SystemRoot']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    files = ['/nologo','/codepage:65001'] + ['/r:' + x + '.dll' for x in
        ('System.Windows.Forms', 'System.Drawing', 'System.Web.Extensions', 'Microsoft.CSharp')]
    icon = src / 'BetterPriceTracker.ico'
    files += [f'/win32icon:{icon}', f'/resource:{icon},BetterPriceTracker.ico']
    units = ['Archive', 'Export', 'Feed', 'FirstRun', 'Recorder', 'Setup', 'Sync']
    assert set(units) == {p.stem for p in src.glob('*.cs')}
    files += [str(src / (unit+'.cs')) for unit in units]
    subprocess.run([csc, '/target:winexe', '/optimize+', f'/out:{exe}', *files], check=True)
    tests = out / 'RecorderTest3.exe'
    subprocess.run([csc, '/define:BPT_TEST','/optimize+', '/main:TestRecorder', f'/out:{tests}',
                    *files, r'tests\recorder.cs'], check=True)
    subprocess.run([tests.resolve()], check=True)
    from recorder_msi import build
    build(out / name, src, exe, version)

def check(data):
    text = '\n'.join([data.decode('latin1'), data.decode('utf-16-le', 'ignore'),
                      data[1:].decode('utf-16-le', 'ignore')])
    if re.search(r'(?ai)[a-z]:[\\/]+users[\\/]|[\w.+-]+@[\w.-]+\.[a-z]{2,}|github\.com/|\.pdb\b|file://', text):
        raise ValueError('Unexpected path, debug information or account link')

for path in (exe, out / name):
    data = path.read_bytes()
    check(data)
    print(f'{path.name}  {len(data):,} bytes  SHA-256 {hashlib.sha256(data).hexdigest()}')
