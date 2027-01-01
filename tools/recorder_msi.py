"""Per-user Windows Installer package. Run on Windows with CPython 3.12.
Only a successful interactive installation or upgrade opens the recorder.
The recorder asks for consent before making any sign-in changes.
"""
import msilib as m
from msilib import schema, sequence

UPGRADE = '{68942FB2-80C6-4747-A366-8480C867D2B4}'
PRODUCTS = {
    '2.5.1': '{31E32572-E48E-488A-8818-00099CCD3E65}',
    '3.0.0': '{FB67F135-630A-4EC1-86CC-E564CE2FF473}',
    '2.6.0': '{748798D4-241E-4805-83AC-8551003C671F}',
}
TITLE = 'Better Price Tracker Recorder'


def build(path, src, exe, version):
    db = m.init_database(str(path), schema, TITLE, PRODUCTS[version], version, 'Darnast')
    info = db.GetSummaryInformation(5)
    info.SetProperty(m.PID_TEMPLATE, 'Intel;1033')
    info.SetProperty(m.PID_PAGECOUNT, 500)
    info.SetProperty(m.PID_WORDCOUNT, 10)  # compressed, per-user, no elevation
    info.Persist()
    del info

    def add(name, *data):
        m.add_data(db, name, data)

    add('Property', ('UpgradeCode', UPGRADE), ('ARPNOMODIFY', '1'),
        ('ARPPRODUCTICON', 'Book.ico'), ('DefaultUIFont', 'Normal'),
        ('ARPURLINFOABOUT', 'https://darnast.vercel.app/darnast-addons/better-price-tracker/recorder/'),
        ('SecureCustomProperties', 'PREVIOUS;NEWERVERSION'))
    add('Upgrade', (UPGRADE, '0.0.0', version, None, 0, None, 'PREVIOUS'),
        (UPGRADE, version, None, None, 2, None, 'NEWERVERSION'))
    add('LaunchCondition', ('Installed OR NOT NEWERVERSION', 'A newer recorder is already installed.'))
    add('Directory', ('TARGETDIR', None, 'SourceDir'),
        ('LocalAppDataFolder', 'TARGETDIR', '.'),
        ('UserPrograms', 'LocalAppDataFolder', 'Programs'),
        ('AppFolder', 'UserPrograms', 'BPT|Better Price Tracker'),
        ('ProgramMenuFolder', 'TARGETDIR', '.'), ('StartupFolder', 'TARGETDIR', '.'))
    add('Feature', ('Recorder', None, TITLE, None, 1, 1, 'AppFolder', 0))
    add('Component',
        ('Program', '{2FB08FC1-35C3-4C6C-B13D-5102AD324365}', 'AppFolder', 0, None, 'RecorderExe'),
        ('Guide', '{BF07C0B8-B54D-461B-B9C7-C2E3A7CBF513}', 'AppFolder', 0, None, 'Readme'),
        ('Menu', '{8F28C889-A49D-465C-80D5-805853025917}', 'ProgramMenuFolder', 4, None, 'MenuKey'))
    add('FeatureComponents', *[('Recorder', k) for k in ('Program', 'Guide', 'Menu')])
    add('Registry', ('MenuKey', 1, r'Software\Darnast\BetterPriceTracker', 'InstalledVersion', version, 'Menu'))
    add('Icon', ('Book.ico', m.Binary(str(src / 'BetterPriceTracker.ico'))))
    add('Shortcut', ('StartMenu', 'ProgramMenuFolder', 'BPT|'+TITLE, 'Menu', '[#RecorderExe]', None,
        'Open the recorder or finish setup', None, 'Book.ico', 0, 1, 'AppFolder'))
    # Only the new, dedicated name created by FirstRun.cs, never the old portable shortcut.
    add('RemoveFile', ('OnRemoval', 'Menu', 'BPTREC~1.LNK|Darnast Better Price Tracker Recorder.lnk', 'StartupFolder', 2))
    cab = m.CAB('Data.cab')
    for file, key, component, filename, v in [
        (exe, 'RecorderExe', 'Program', 'BPTREC.EXE|BPTRecorder.exe', version+'.0'),
        (src / 'README.txt', 'Readme', 'Guide', 'README.txt', None)
    ]:
        seq, _ = cab.append(str(file), file.name, key)
        add('File', (key, component, filename, file.stat().st_size, v, None, 512, seq))
    cab.commit(db)

    # Standard MSI consent dialog, with a clean cancellation path. Run the
    # user-facing app only in the interactive client, never from the service.
    add('TextStyle', ('Normal', 'Segoe UI', 9, None, 0), ('Heading', 'Segoe UI', 13, None, 1))
    add('Dialog', ('Welcome', 50, 50, 352, 179, 3, '[ProductName]', 'Install', 'Install', 'Cancel'))
    add('Control',
        ('Welcome','Heading','Text',15,12,325,24,3,None,'{\\Heading}Better Price Tracker Recorder '+version,None,None),
        ('Welcome','Body','Text',15,43,322,43,3,None,
         'Install for your Windows account in [AppFolder] and add a Start menu shortcut.',None,None),
        ('Welcome','Prompt','Text',15,89,322,42,3,None,
         'Close WoW. If a recorder is running, choose Exit recorder in its tray menu. Setup will open after installation to review your history and Windows sign-in.',None,None),
        ('Welcome','Install','PushButton',175,143,78,21,3,None,'&Install','Cancel',None),
        ('Welcome','Cancel','PushButton',260,143,78,21,3,None,'&Cancel','Install',None))
    add('ControlEvent', ('Welcome','Install','EndDialog','Return','1',1),
        ('Welcome','Cancel','EndDialog','Exit','1',1))
    add('CustomAction', ('OpenRecorder', 18+192, 'RecorderExe', '/welcome'))
    add('InstallUISequence', ('FindRelatedProducts',None,200), ('LaunchConditions',None,300),
        ('CostInitialize',None,800), ('FileCost',None,900), ('CostFinalize',None,1000),
        ('Welcome','NOT Installed AND NOT REMOVE',1200), ('ExecuteAction',None,1300),
        ('OpenRecorder','NOT Installed AND NOT REMOVE AND UILevel = 5',1400))
    actions = {'FindRelatedProducts','CostInitialize','FileCost','CostFinalize','InstallValidate',
               'InstallInitialize','ProcessComponents','UnpublishFeatures','RemoveShortcuts',
               'RemoveRegistryValues','RemoveFiles','RemoveFolders','InstallFiles','CreateShortcuts',
               'WriteRegistryValues','RegisterUser','RegisterProduct','PublishFeatures',
               'PublishProduct','InstallFinalize'}
    # 2.5.1 removes the managed sign-in link when its Menu component goes away.
    # Register the same components and paths for the new product first so they
    # remain referenced. Keep both operations in the rollback transaction.
    add('InstallExecuteSequence', *[row for row in sequence.InstallExecuteSequence if row[0] in actions],
        ('LaunchConditions',None,300), ('InstallExecute','PREVIOUS',6500),
        ('RemoveExistingProducts','PREVIOUS',6550))
    add('AdminExecuteSequence', *sequence.AdminExecuteSequence)
    add('AdminUISequence', *[row for row in sequence.AdminUISequence if row[2]>0])
    db.Commit()

