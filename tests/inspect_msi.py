"""Test MSI structure, installed payload and directory resolution, without installing."""
from pathlib import Path
import ctypes as c
import hashlib
import msilib as m
import os
import subprocess
import tempfile

os.chdir(Path(__file__).resolve().parents[1])
if not __debug__:
    raise SystemExit('Run without -O to keep all checks enabled.')
version='3.0.0'
package=Path(f'dist/Better-Price-Tracker-Recorder-{version}-Setup.msi').resolve()
db=m.OpenDatabase(str(package),m.MSIDBOPEN_READONLY)
info = db.GetSummaryInformation(0)
assert info.GetProperty(m.PID_WORDCOUNT)==10
assert info.GetProperty(m.PID_AUTHOR) in (b'Darnast', 'Darnast')
def rows(table, database=db):
    view=database.OpenView("SELECT * FROM "+table)
    view.Execute(None)
    result=[]
    while rec:=view.Fetch():
        result.append([rec.GetString(i) for i in range(1,rec.GetFieldCount()+1)])
    view.Close()
    return result
props=dict(rows("Property"))
assert props['Manufacturer']=='Darnast'
assert props["ProductVersion"]==version and 'ALLUSERS' not in props
# Match the per-user 2.5.1 package. The executable and installer versions
# must both advance, without losing component ownership during replacement.
upgrade='{68942FB2-80C6-4747-A366-8480C867D2B4}'
prior_code='{31E32572-E48E-488A-8818-00099CCD3E65}'
assert props['ProductCode']=='{FB67F135-630A-4EC1-86CC-E564CE2FF473}' and props['ProductCode'] not in (prior_code,'{748798D4-241E-4805-83AC-8551003C671F}')
assert props['UpgradeCode']==upgrade and props['ProductLanguage']=='1033'
assert tuple(map(int, version.split('.'))) > (2,6,0)
assert set(props['SecureCustomProperties'].split(';'))=={'PREVIOUS','NEWERVERSION'}
assert {tuple(r) for r in rows('Upgrade')}=={
    (upgrade,'0.0.0',version,'','0','','PREVIOUS'),
    (upgrade,version,'','','2','','NEWERVERSION')}
assert rows('LaunchCondition')[0][0]=='Installed OR NOT NEWERVERSION'
assert {tuple(r) for r in rows('Component')}=={
    ('Program','{2FB08FC1-35C3-4C6C-B13D-5102AD324365}','AppFolder','0','','RecorderExe'),
    ('Guide','{BF07C0B8-B54D-461B-B9C7-C2E3A7CBF513}','AppFolder','0','','Readme'),
    ('Menu','{8F28C889-A49D-465C-80D5-805853025917}','ProgramMenuFolder','4','','MenuKey')}
assert set(r[1] for r in rows('FeatureComponents') if r[0]=='Recorder')=={'Program','Menu','Guide'}
assert rows('Registry')==[['MenuKey','1',r'Software\Darnast\BetterPriceTracker','InstalledVersion',version,'Menu']]
prior=package.with_name('Better-Price-Tracker-Recorder-2.5.1-Setup.msi')
if prior.exists():
    assert hashlib.sha256(prior.read_bytes()).hexdigest()=='a4cd324b1368f79ca0ef97713e89c1cca82211ad4abd5aac12f1cc79d3117402'
    previous=m.OpenDatabase(str(prior),m.MSIDBOPEN_READONLY)
    old=dict(rows('Property',previous))
    assert old['ProductCode']==prior_code and old['UpgradeCode']==upgrade
    assert previous.GetSummaryInformation(0).GetProperty(m.PID_REVNUMBER)!=db.GetSummaryInformation(0).GetProperty(m.PID_REVNUMBER)
    for table in ('Component','FeatureComponents','Directory','Shortcut','RemoveFile'):
        assert sorted(rows(table,previous))==sorted(rows(table)),table
    assert sorted(f[:3] for f in rows('File',previous))==sorted(f[:3] for f in rows('File'))
    print('PASS shared component identities and install paths match the released 2.5.1 MSI')
assert rows('CustomAction')==[['OpenRecorder','210','RecorderExe','/welcome']]
execute={k:(condition,int(n)) for k,condition,n in rows('InstallExecuteSequence')}
assert 'OpenRecorder' not in execute
ui={k:(condition,int(n)) for k,condition,n in rows('InstallUISequence')}
for sequence in (ui,execute):
    assert sequence['FindRelatedProducts'][1]<sequence['LaunchConditions'][1]<sequence['CostFinalize'][1]
assert execute['InstallExecute'][0]==execute['RemoveExistingProducts'][0]=='PREVIOUS'
assert (execute['InstallInitialize'][1]<execute['ProcessComponents'][1]<execute['RegisterProduct'][1]
        <execute['PublishProduct'][1]<execute['InstallExecute'][1]<execute['RemoveExistingProducts'][1]
        <execute['InstallFinalize'][1])
assert ui['Welcome'][1]<ui['ExecuteAction'][1]<ui['OpenRecorder'][1]
assert 'UILevel = 5' in ui['OpenRecorder'][0] and 'NOT Installed' in ui['OpenRecorder'][0]
assert rows('Shortcut')[0][4]=='[#RecorderExe]'
assert {r[0] for r in rows('File')}=={'RecorderExe','Readme'}
assert rows('RemoveFile')==[['OnRemoval','Menu','BPTREC~1.LNK|Darnast Better Price Tracker Recorder.lnk','StartupFolder','2']]
api=c.WinDLL("msi")
pe_version=c.create_unicode_buffer(64)
length=c.c_uint(len(pe_version))
assert api.MsiGetFileVersionW(str(Path('dist/BPTRecorder.exe').resolve()),pe_version,c.byref(length),None,None)==0
assert pe_version.value==version+'.0'==next(r[4] for r in rows('File') if r[0]=='RecorderExe')
print('PASS 2.5.1 upgrade range, downgrade protection, shared startup component, transactional removal and EXE version')
h,v,r=(c.c_uint() for i in range(3))
assert api.MsiOpenDatabaseW(str(package),None,c.byref(h))==0
assert api.MsiDatabaseOpenViewW(h,"SELECT "+chr(96)+"Data"+chr(96)+" FROM _Streams WHERE "+chr(96)+"Name"+chr(96)+"='Data.cab'",c.byref(v))==0
assert api.MsiViewExecute(v,0)==0 and api.MsiViewFetch(v,c.byref(r))==0
size=c.c_uint(api.MsiRecordDataSize(r,1))
data=c.create_string_buffer(size.value)
assert api.MsiRecordReadStream(r,1,data,c.byref(size))==0 and data.raw.startswith(b'MSCF')
for handle in (r,v,h):api.MsiCloseHandle(handle)
scratch=Path(tempfile.mkdtemp(dir=package.parent))
cab=scratch/'Data.cab'
cab.write_bytes(data.raw[:size.value])
subprocess.run(['expand.exe',str(cab),'-F:*',str(scratch)],check=True,stdout=subprocess.PIPE)
assert (scratch/'RecorderExe').read_bytes()==Path('dist/BPTRecorder.exe').read_bytes()
assert (scratch/'Readme').read_bytes()==Path('companion/BetterPriceTracker/README.txt').read_bytes()
assert set(p.name for p in scratch.iterdir())=={'RecorderExe','Readme','Data.cab'}
print('PASS embedded cabinet, exact EXE and README, per-user, Start menu, uninstall and launch sequence')
session=c.c_uint()
api.MsiSetInternalUI(2, None)
assert api.MsiOpenPackageExW(str(package),1,c.byref(session))==0
for action in ['FindRelatedProducts','LaunchConditions','CostInitialize','FileCost','CostFinalize']:
    assert api.MsiDoActionW(session,action)==0,action
def get(name):
    sz=c.c_uint(1024)
    val=c.create_unicode_buffer(1024)
    assert api.MsiGetPropertyW(session,name,val,c.byref(sz))==0
    return val.value
assert Path(get('AppFolder'))==Path(get('LocalAppDataFolder'))/'Programs/Better Price Tracker'
assert not get('ALLUSERS')
api.MsiCloseHandle(session)
print('PASS Windows Installer session calculated per-user install path under LocalAppData')
