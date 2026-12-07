"""Static Unity asset checks only; does not compile C# or execute Unity physics/navigation.
Run: PYTHONPATH=/tmp/phasma-syntax-tools python Tools/check_assets.py
"""
from pathlib import Path
import json
import re
import struct
import wave
from array import array
from itertools import combinations
import yaml
from tree_sitter import Language, Parser
import tree_sitter_c_sharp

root = Path(__file__).resolve().parents[1]
assets = root / 'Assets'
parser = Parser(Language(tree_sitter_c_sharp.language()))
sources = list(assets.rglob('*.cs'))
for path in sources:
    assert not parser.parse(path.read_bytes()).root_node.has_error, f'C# syntax: {path}'
    assert path.with_suffix(path.suffix + '.meta').exists(), f'Missing metadata: {path}'
guid_format = re.compile(r"[0-9a-f]{32}")
guids = {}
for path in assets.rglob('*.meta'):
    match = re.search(r'^guid: (\S+)$', path.read_text(), re.M)
    assert match and guid_format.fullmatch(match[1]), f'Invalid metadata GUID: {path}'
    assert match[1] not in guids, f'Duplicate GUID: {path}, {guids.get(match[1])}'
    guids[match[1]] = path

def scene_objects(path):
    text = path.read_text()
    for match in re.finditer(r'\bguid:[ \t]*([^,}\s]*)', text):
        assert guid_format.fullmatch(match[1]), f'Invalid scene GUID {match[1]!r}: {path}'
    objects = {}
    for block in re.split(r'(?=^--- !u!)', text, flags=re.M)[1:]:
        fid = int(re.search(r'&(\d+)', block)[1])
        assert fid not in objects, f'Duplicate object {fid}: {path}'
        objects[fid] = yaml.safe_load(block.split('\n', 1)[1])
    for value in objects.values():
        def references(item):
            if isinstance(item, dict):
                if 'fileID' in item and 'guid' not in item:
                    assert item['fileID'] == 0 or item['fileID'] in objects, f'Broken local reference {item}: {path}'
                for child in item.values(): references(child)
            elif isinstance(item, list):
                for child in item: references(child)
        references(value)
    for fid, obj in objects.items():
        if 'GameObject' in obj:
            for component in obj['GameObject']['m_Component']:
                data = next(iter(objects[component['component']['fileID']].values()))
                assert data['m_GameObject']['fileID'] == fid, f'Component owner mismatch: {path}/{fid}'
    return objects

binder = assets / 'Resources/Journal/FieldBinder.fbx'
binder_importer = yaml.safe_load(binder.with_suffix('.fbx.meta').read_text())['ModelImporter']
assert not binder_importer['meshes']['addColliders'] and not binder_importer['importAnimation']
assert binder_importer['animations']['isReadable']
binder_data = binder.read_bytes()
assert all(name + b'\0\1Geometry' in binder_data for name in (b'BinderBase', b'BinderCover', b'BinderClosed', b'BinderLeaf'))
for name in ('PageInk', 'PagePaper'):
    assert (binder.parent / f'{name}.shader').is_file()
    assert (binder.parent / f'{name}.shader.meta').is_file()
[binder_surface] = binder_importer['externalObjects']
assert binder_surface['first']['name'] == 'FieldBinderSurface'
binder_material = guids[binder_surface['second']['guid']]
assert binder_material == binder.parent / 'FieldBinderSurface.mat.meta'
binder_texture = re.search(r'_BaseMap:\n\s+m_Texture: \{fileID: 2800000, guid: (\w+)', binder_material.with_suffix('').read_text())
assert binder_texture and guids[binder_texture[1]] == binder.parent / 'FieldBinderColor.jpg.meta'
assert (binder.parent / 'BookmarkPaper.png').read_bytes().startswith(b'\x89PNG\r\n\x1a\n')

shelf_prefab = assets / 'ArchivePresentation/Details/BasementShelfContents.prefab'
shelf_guid = re.search(r'^guid: (\w+)$', shelf_prefab.with_suffix('.prefab.meta').read_text(), re.M)[1]
shelf_props = scene_objects(shelf_prefab)
assert {next(iter(obj)) for obj in shelf_props.values()} == {'GameObject', 'Transform', 'MeshRenderer', 'MeshFilter'}
assert len(shelf_props[100001]['Transform']['m_Children']) == 16
for obj in shelf_props.values():
    if 'MeshFilter' in obj:
        assert guids[obj['MeshFilter']['m_Mesh']['guid']].with_suffix('').is_file()
    if 'MeshRenderer' in obj:
        assert all(guids[mat['guid']].with_suffix('').is_file() for mat in obj['MeshRenderer']['m_Materials'])

cross_model = assets / 'ArchivePresentation/Details/ArchiveCross.fbx'
cross_meta = cross_model.with_suffix('.fbx.meta')
cross_parts = {row['first'][43]: row['second'] for row in
               yaml.safe_load(cross_meta.read_text())['ModelImporter']['internalIDToNameTable']}
cross_data = cross_model.read_bytes()
assert all(name.encode() + b'\0\1Geometry' in cross_data for name in cross_parts.values())
sprint_breath = assets / 'Audio/ArchiveDecember/SprintExhaustion.wav'
with wave.open(str(sprint_breath)) as clip:
    assert clip.getnchannels() == 1 and 2.3 <= clip.getnframes() / clip.getframerate() <= 2.5

for scene in ['Prototype', 'RoomSearchPrototype', 'ArchiveInvestigation', 'ArchiveExperiment']:
    objects = scene_objects(assets / f'Scenes/{scene}.unity')
    def mono(fid): return objects[fid]['MonoBehaviour']
    for fid, cls in [(513613271, 'GhostHidingKnowledge'), (513613272, 'GhostHearing'), (513613273, 'GhostHidingInvestigation')]:
        data = mono(fid)
        assert data['m_GameObject']['fileID'] == 513613253
        assert data['m_EditorClassIdentifier'] == 'Assembly-CSharp::' + cls
    pickup_guid = re.search('guid: (\\w+)', (assets / 'Scripts/Items/PickupItem.cs.meta').read_text())[1]
    noise_guid = re.search('guid: (\\w+)', (assets / 'Scripts/Items/ThrownItemNoise.cs.meta').read_text())[1]
    item_audio_guid = re.search('guid: (\\w+)', (assets / 'Scripts/Audio/ItemAudio.cs.meta').read_text())[1]
    door_guid = re.search('guid: (\\w+)', (assets / 'Scripts/World/Door.cs.meta').read_text())[1]
    door_audio_guid = re.search('guid: (\\w+)', (assets / 'Scripts/Audio/DoorAudio.cs.meta').read_text())[1]
    components = [obj['MonoBehaviour'] for obj in objects.values() if 'MonoBehaviour' in obj]
    if scene != 'Prototype':
        [movement] = [data for data in components if
                      data.get('m_EditorClassIdentifier') == 'Assembly-CSharp::PlayerMovement']
        breath = movement['exhaustionBreath']
        assert breath['fileID'] == 8300000 and guids[breath['guid']] == sprint_breath.with_suffix('.wav.meta')
        [body_visual] = [data for data in components if
                         data.get('m_EditorClassIdentifier') == 'Assembly-CSharp::PlayerBodyVisual']
        assert body_visual['handsFreeEquipment']
        [defensive] = [data for data in components if
                       data.get('m_EditorClassIdentifier') == 'Assembly-CSharp::DefensiveItemSetup']
        for field in ('crossUpright', 'crossBeam'):
            ref = defensive[field]
            assert guids[ref['guid']] == cross_meta and cross_parts[ref['fileID']].lower() == field.lower()
        for field in ('crossWood', 'crossBrass', 'saltMesh', 'saltMaterial'):
            assert guids[defensive[field]['guid']].with_suffix('').is_file()
    [journal_screen] = [data for data in components if
        data.get('m_EditorClassIdentifier') == 'Assembly-CSharp::JournalScreen']
    assert journal_screen['viewCamera'] == {'fileID': 330585545}
    [scene_visual] = [data for data in components if
        data.get('m_EditorClassIdentifier') == 'Assembly-CSharp::GhostModelVisual']
    assert scene_visual['appearance'] == (0 if scene == 'ArchiveInvestigation' else 1)
    if scene.startswith('Archive'):
        dressing = objects[841000000]['PrefabInstance']
        assert dressing['m_SourcePrefab']['guid'] == shelf_guid
        assert dressing['m_Modification']['m_TransformParent'] == {'fileID': 800000032}
        assert {'fileID': 841000001} in objects[800000032]['Transform']['m_Children']
    for field, name in [('pageOpen', 'JournalPageImmediate'), ('pageTurn', 'JournalPageImmediate'), ('pencil', 'JournalPencilImmediate')]:
        cue = journal_screen[field]
        assert cue['fileID'] == 8300000 and guids[cue['guid']] == assets / f'Audio/ArchiveDecember/{name}.wav.meta'
    for pickup in [data for data in components if data['m_Script']['guid'] == pickup_guid]:
        assert any(data['m_GameObject'] == pickup['m_GameObject'] and data['m_Script']['guid'] == noise_guid for data in components)
        assert any(data['m_GameObject'] == pickup['m_GameObject'] and data['m_Script']['guid'] == item_audio_guid for data in components)
    for door in [data for data in components if data['m_Script']['guid'] == door_guid]:
        assert any(data['m_GameObject'] == door['m_GameObject'] and data['m_Script']['guid'] == door_audio_guid for data in components)
    if scene == 'RoomSearchPrototype':
        zone = mono(65000003)
        assert zone['door']['fileID'] == 65000102 and zone['approachPoint']['fileID'] == 65000051
        assert objects[65000002]['BoxCollider']['m_IsTrigger'] == 1
        nav = mono(1971981892)
        assert {65000014, 65000024, 65000034, 65000044}.issubset({ref['fileID'] for ref in nav['geometry']})
        assert {1556033313, 65000114, 66000014} == {ref['fileID'] for ref in nav['movingObstacles']}
        assert mono(65000102)['initiallyOpen'] == 0 and mono(65000102)['openAngle'] == -90
        # Closet root/body remain inside the Bedroom's existing six-metre footprint.
        position = objects[65000001]['Transform']['m_LocalPosition']
        assert -8 < position['x'] - 1.075 and position['x'] + 1.075 < -2
        assert -3 < position['z'] - 1.075 and position['z'] + 1.075 < 3
        # Stationary seal and rotating leaf have different parents: opening cannot rotate the seal away.
        assert mono(66000002)['leafPivot']['fileID'] == 66000031 and mono(66000002)['initiallyOpen'] == 1
        assert objects[66000021]['Transform']['m_Father']['fileID'] == 66000001
        assert objects[66000011]['Transform']['m_Father']['fileID'] == 66000031
        barrier = objects[66000022]['BoxCollider']
        assert barrier['m_Enabled'] == 0 and barrier['m_IsTrigger'] == 0
        assert barrier['m_Size']['x'] >= 2 and barrier['m_Size']['y'] >= 3
        assert mono(66000102)['entrance']['fileID'] == 66000002 and mono(66000102)['exitBarrier']['fileID'] == 66000022
        assert mono(66000102)['session']['fileID'] == 50010002
        assert {ref['fileID'] for ref in mono(66000102)['roomLights']} == {2017521005, 60010006}
        assert mono(513613274)['hunt']['fileID'] == 513613261
        assert mono(1277915033)['m_GameObject']['fileID'] == 1277915010
        for reference in [mono(66000202)['profile'], mono(513613261)['sequenceProfile']]:
            assert reference['guid'] in guids and reference['fileID'] == 11400000
    print(f'{scene}: {len(objects)} unique objects; local references, owners and sound/hiding wiring passed.')
    if scene == 'ArchiveExperiment':
        experiment = objects

# The front end is a separate build scene; all mission choices are authored, not Inspector TODOs.
menu = scene_objects(assets / 'Scenes/MainMenu.unity')
catalog_guid = re.search(r'^guid: (\w+)', (assets / 'Settings/MissionPreparation.asset.meta').read_text(), re.M)[1]
assert menu[1002]['MonoBehaviour']['catalog']['guid'] == catalog_guid
assert sum('Camera' in obj for obj in menu.values()) == 1
assert sum('AudioListener' in obj for obj in menu.values()) == 1
assert menu[330585546]['Transform']['m_Father']['fileID'] == 0
main = scene_objects(assets / 'Scenes/RoomSearchPrototype.unity')
setup = main[50010005]['MonoBehaviour']
assert setup['catalog']['guid'] == catalog_guid
assert setup['carriedInventory'] == {'fileID': 1277915030}
assert not setup['equipOnDirectPlay'], 'Direct Play should keep the small-house test items in the scene.'
spawns = setup['equipment']
assert {row['id'] for row in spawns} == set(range(6)) and len(spawns) == 6
expected_items = ['FlashLight', 'Thermometer', 'EMFReader', 'UVFlashlight', 'GhostWritingBook', 'MotionSensor']
for row in spawns:
    item = main[row['item']['fileID']]['GameObject']
    assert item['m_Name'] == expected_items[row['id']] and item['m_IsActive'] == 1
assert main[331973595]['GameObject']['m_IsActive'] == 0, 'Do not resurrect the old ward.'
for fid in [513613254, 50020002]:
    assert main[fid]['MonoBehaviour']['missionSetup']['fileID'] == 50010005
power = main[68000005]['MonoBehaviour']
assert power['initiallyPowered'] == 0 and power['indicator']['fileID'] == 68000013
for fid in [2017521005, 60010006]:
    switch = main[fid]['MonoBehaviour']
    assert switch['circuit']['fileID'] == 68000005
    assert main[switch['targetLight']['fileID']]['Light']['m_Enabled'] == 1, 'Logical initial switch position must survive circuit startup.'
assert 68000004 in {ref['fileID'] for ref in main[1971981892]['MonoBehaviour']['geometry']}
assert main[50010004]['MonoBehaviour']['buildingPower']['fileID'] == 68000005
assert main[68000022]['Light']['m_Enabled'] == 1

def asset_data(path): return yaml.safe_load(path.read_text().split('\n', 3)[3])['MonoBehaviour']
catalog = asset_data(assets / 'Settings/MissionPreparation.asset')
maps = [option['sceneName'] for option in catalog['maps']]
assert maps == ['ArchiveExperiment']
assert all(option['displayName'] and option['description'] for option in catalog['maps'])
assert len(catalog['equipment']) == 8 and {option['id'] for option in catalog['equipment']} == set(range(8))
previews = [option['preview'] for option in catalog['maps'] + catalog['equipment']]
assert len({preview['guid'] for preview in previews}) == len(previews)
for preview in previews:
    assert preview['fileID'] == 2800000
    meta = guids[preview['guid']]
    assert meta.parent == assets / 'ArchivePresentation/Dispatch' and meta.with_suffix('').is_file()
assert len(catalog['difficulties']) == 3
for reference in catalog['difficulties']:
    profile = asset_data(Path(str(guids[reference['guid']])[:-5]))
    for field in ['huntSpeedMultiplier', 'huntDurationMultiplier', 'huntCheckIntervalMultiplier']:
        assert profile[field] > 0
normal_path = Path(str(guids[catalog['defaultDifficulty']['guid']])[:-5])
assert normal_path.name == 'DifficultyNormal.asset'
normal = asset_data(normal_path)
assert all(value == 1 for key, value in normal.items() if key.endswith('Multiplier'))
build = yaml.safe_load((root / 'ProjectSettings/EditorBuildSettings.asset').read_text().split('\n', 3)[3])['EditorBuildSettings']['m_Scenes']
assert build[0]['path'] == 'Assets/Scenes/InvestigationHub.unity' and build[0]['enabled'] == 1
for scene in build:
    if not scene['enabled']: continue
    assert (root / scene['path']).exists()
    assert guids[scene['guid']] == root / (scene['path'] + '.meta')
print(f'MainMenu: {len(menu)} objects; build order, difficulty/catalog, equipment and power references passed.')

enabled = {Path(scene['path']).stem for scene in build if scene['enabled']}
assert enabled == set(maps + ['InvestigationHub', 'MainMenu'])
hub = scene_objects(assets / 'Scenes/InvestigationHub.unity')
hub_scripts = {obj['MonoBehaviour'].get('m_EditorClassIdentifier'): obj['MonoBehaviour']
               for obj in hub.values() if 'MonoBehaviour' in obj}
assert hub_scripts['Assembly-CSharp::DeskBriefing']['m_GameObject'] == {'fileID': 75702200}
assert {'fileID': 75702201} in hub[9223372036854775807]['SceneRoots']['m_Roots']
briefing = hub[75702201]['Transform']['m_LocalPosition']
desk = hub[75100801]['Transform']
desk_at, desk_size = desk['m_LocalPosition'], desk['m_LocalScale']
assert abs(briefing['x'] - desk_at['x']) < desk_size['x'] / 2 - 0.18
assert 0.038 < briefing['y'] - (desk_at['y'] + desk_size['y'] / 2) < 0.05
assert not hub[75702204]['BoxCollider']['m_IsTrigger'] and hub[75702204]['BoxCollider']['m_Enabled']
mesh_ref = hub[75702202]['MeshFilter']['m_Mesh']
assert guids[mesh_ref['guid']] == binder.with_suffix('.fbx.meta')
assert {row['first'][43]: row['second'] for row in binder_importer['internalIDToNameTable']}[mesh_ref['fileID']] == 'BinderClosed'
assert hub_scripts['Assembly-CSharp::PlayerJournalController']['openFromDeskOnly']
assert hub_scripts['Assembly-CSharp::JournalScreen']['introduction']
for filename, size in [('BookmarkIcons', (384, 64))] + [(f'ShiftNotes{i}', (800, 1000)) for i in range(1, 7)]:
    art = assets / f'Resources/Journal/{filename}.png'
    assert struct.unpack('>II', art.read_bytes()[16:24]) == size
    assert art.with_suffix('.png.meta').exists()
hub_breath = hub_scripts['Assembly-CSharp::PlayerMovement']['exhaustionBreath']
assert hub_breath['fileID'] == 8300000 and guids[hub_breath['guid']] == sprint_breath.with_suffix('.wav.meta')
assert hub_scripts['Assembly-CSharp::PlayerBodyVisual']['handsFreeEquipment']
assert hub[1002]['MonoBehaviour']['isHub'] == 1
assert hub[1002]['MonoBehaviour']['catalog']['guid'] == catalog_guid
assert sum('Camera' in obj for obj in hub.values()) == 1
assert any(obj.get('GameObject', {}).get('m_Name') == 'Planning Desk' for obj in hub.values())
phone = hub[74000021]['MonoBehaviour']
assert phone['m_EditorClassIdentifier'] == 'Assembly-CSharp::HubPhone'
assert phone['menu'] == {'fileID': 1002}
body = hub[phone['phoneBody']['fileID']]['BoxCollider']
assert body['m_GameObject'] == phone['m_GameObject'] and body['m_Enabled'] and not body['m_IsTrigger']
reader = hub[phone['playerInput']['fileID']]['MonoBehaviour']
assert reader['m_EditorClassIdentifier'] == 'Assembly-CSharp::PlayerInputReader'
assert reader['inputActions']['guid'] in guids
assert hub[330585546]['Transform']['m_Father'] == {'fileID': 1277915012}
assert hub[1277915014]['MonoBehaviour']['headTransform'] == {'fileID': 330585546}
hub_crouch = hub[1277915019]['MonoBehaviour']
assert hub_crouch['m_EditorClassIdentifier'] == 'Assembly-CSharp::PlayerCrouch'
assert hub_crouch['m_GameObject'] == {'fileID': 1277915010}
assert hub_crouch['headTransform'] == hub[1277915014]['MonoBehaviour']['headTransform']
assert hub_crouch['crouchingHeadY'] < hub_crouch['standingHeadY']
assert phone['playerCamera'] == {'fileID': 330585545}
assert all(hub[i]['BoxCollider']['m_Enabled'] for i in range(74000000, 74000010))
assert phone['preparationArrival'] == {'fileID': 75003101}
assert 'hubArrival' not in phone
arrival = hub[75003101]['Transform']['m_LocalPosition']
assert 18.5 < arrival['x'] < 29.5 and -4.5 < arrival['z'] < 4.5 and arrival['y'] > 1
assert all(hub[75000004 + 10*i]['BoxCollider']['m_Enabled'] for i in range(6))
for kind in range(4):
    base = 75001000 + 10*kind
    station = hub[base+5]['MonoBehaviour']
    assert station['kind'] == kind and station['prompt']
    assert station['m_GameObject'] == {'fileID': base}
    assert hub[base+4]['BoxCollider']['m_GameObject'] == station['m_GameObject']
    assert hub[base+4]['BoxCollider']['m_Enabled'] and not hub[base+4]['BoxCollider']['m_IsTrigger']
assert hub[75001035]['MonoBehaviour']['prompt'] == 'Выйти из игры'
assert hub[75109002]['MonoBehaviour']['m_EditorClassIdentifier'] == 'Assembly-CSharp::WorldAudio'
assert hub[75109003]['MonoBehaviour']['defaultHardFloor']
assert guids[phone['backgroundMusic']['guid']] == assets / 'Audio/ArchiveAmbience/HouseRoomTone.wav.meta'

ring_path = Path(str(guids[phone['ring']['guid']])[:-5])
with wave.open(str(ring_path), 'rb') as stream:
    rate = stream.getframerate()
    assert stream.getnframes() == rate * 2 and stream.getnchannels() == 1 and stream.getsampwidth() == 2
    ring = struct.unpack('<' + 'h' * (rate * 2), stream.readframes(rate * 2))
    assert max(map(abs, ring[:rate // 2])) > 1000
    assert not any(ring[rate // 2:rate * 9 // 10])
    assert max(map(abs, ring[rate:rate * 14 // 10])) > 1000
    assert not any(ring[rate * 15 // 10:])
print('Hub player, preparation arrival, four stations, equipment/map images, journal sounds and phone rings passed.')


archive = scene_objects(assets / 'Scenes/ArchiveInvestigation.unity')
def archive_component(fid): return archive[fid]['MonoBehaviour']
for fid in [50010002, 50010003, 50010004, 50010005, 50030063, 66000102]:
    assert archive_component(fid)['m_Enabled'] == 1
archive_setup = archive_component(50010005)
assert archive_setup['equipment'] == setup['equipment']
assert archive_setup['carriedInventory'] == {'fileID': 1277915030}
assert archive_setup['equipOnDirectPlay']
assert len(archive_setup['reservePositions']) >= len(catalog['equipment'])
assert all(option.get('carriedSlots') == 3 for option in catalog['maps'])

route = archive_component(75500001)
assert route['m_EditorClassIdentifier'] == 'Assembly-CSharp::ArchiveMissionRoute'
assert route['workroom'] == {'fileID': 50030063}
assert route['session'] == archive_component(66000102)['session'] == {'fileID': 50010002}
assert archive_component(50010004)['archiveRoute'] == {'fileID': 75500001}
assert archive_component(50010004)['safeZone'] == {'fileID': 75400003}
assert archive_component(50030055)['route'] == {'fileID': 75500001}
assert route['entrance'] == {'fileID': 66000002}
assert archive_component(route['entrance']['fileID'])['lockedBarrier'] == {'fileID': 66000022}
assert not archive_component(66000002)['initiallyOpen'] and not archive_component(66000002)['allowGhostInteraction']
assert archive_component(66000102)['entrance'] == route['entrance']
assert archive_component(66000102)['exitBarrier'] == {'fileID': 0}

experiment_route = experiment[75500001]['MonoBehaviour']
assert experiment_route['frontScareChance'] == 1
for field, filename in [('arrivalReply', 'ArchiveArrivalVoice'), ('dispatchReply', 'ArchiveDispatchVoice'),
                        ('alternateExitReply', 'ArchiveAlternateExitVoice')]:
    reference = experiment_route[field]
    voice = assets / f'Audio/ArchiveDecember/{filename}.wav'
    assert reference['fileID'] == 8300000 and guids[reference['guid']] == voice.with_suffix('.wav.meta')
    with wave.open(str(voice)) as clip:
        assert (clip.getnchannels(), clip.getsampwidth(), clip.getframerate()) == (1, 2, 24000)
        assert 1.0 <= clip.getnframes() / clip.getframerate() <= 3.0
assert experiment_route['companyCarVisual'] == route['companyCarVisual']
assert route['companyCarVisual'] == {'fileID': 0}
for field, filename in [('carPaint', 'Body'), ('carRubber', 'Tyres'), ('carGlass', 'Windshield'),
                        ('carChrome', 'Chrome'), ('carTailLamp', 'RearLamp'), ('carHeadLamp', 'LampGlass')]:
    assert route[field] == experiment_route[field]
    assert guids[route[field]['guid']].name == f'{filename}.mat.meta'
assert guids[archive[68000022]['Light']['m_Cookie']['guid']] == assets / 'ArchivePresentation/Dispatch/FluorescentDistribution.png.meta'
assert 'frontExit' not in route and 'departureCurb' not in route
scare = experiment[experiment_route['frontExit']['fileID']]['MonoBehaviour']
assert scare['m_EditorClassIdentifier'] == 'Assembly-CSharp::ArchiveThresholdScare'
assert scare['entrance'] == experiment_route['entrance'] == route['entrance']
assert scare['serviceExit'] == experiment[66000102]['MonoBehaviour']['secondaryExit']
assert scare['head'] == experiment[1277915014]['MonoBehaviour']['headTransform']
entrance = experiment[scare['entrance']['fileID']]['MonoBehaviour']
for handle_key, pivot_key in (('leftHandle', 'leafPivot'), ('rightHandle', 'pairedLeafPivot')):
    handle = experiment[scare[handle_key]['fileID']]['Transform']
    assert handle['m_Father'] == entrance[pivot_key]
    owner = experiment[handle['m_GameObject']['fileID']]['GameObject']
    assert any('MeshRenderer' in experiment[ref['component']['fileID']] for ref in owner['m_Component'])
assert experiment[scare['frontApproach']['fileID']]['GameObject']['m_IsActive']
assert not experiment[scare['chasm']['fileID']]['GameObject']['m_IsActive']
assert experiment[1277915011]['CharacterController']['m_Radius'] == 0.35
assert archive[1277915011]['CharacterController']['m_Radius'] == 0.5
pickup = experiment[experiment_route['departureCurb']['fileID']]['Transform']['m_LocalPosition']
arrival_curb = experiment[experiment_route['curb']['fileID']]['Transform']['m_LocalPosition']
assert pickup['x'] > 22 and pickup['z'] > 14 and arrival_curb['z'] < -10
for slot, max_seconds in (('impact', 2.5), ('caughtBreath', 1.0)):
    clip = guids[scare[slot]['guid']].with_suffix('')
    with wave.open(str(clip), 'rb') as stream:
        assert stream.getnchannels() == 1 and stream.getframerate() == 24000
        assert 0.5 < stream.getnframes() / stream.getframerate() <= max_seconds

experimental_doors = [r['MonoBehaviour'] for r in experiment.values() if 'MonoBehaviour' in r
                      and r['MonoBehaviour'].get('m_EditorClassIdentifier') == 'Assembly-CSharp::Door'
                      and r['MonoBehaviour']['m_GameObject']['fileID'] not in (65000100, 72000100, 842000100)]
assert len(experimental_doors) == 15
safe_room_door = experiment[experiment[66000102]['MonoBehaviour']['safeRoomDoor']['fileID']]['MonoBehaviour']
assert safe_room_door in experimental_doors and not safe_room_door['allowGhostInteraction']
experimental_casings = {row['GameObject']['m_Name'].removesuffix(' casing'): row['GameObject']
                        for row in experiment.values() if 'GameObject' in row and row['GameObject']['m_Name'].endswith(' casing')}
fitted_frames = assets / 'ArchivePresentation/Experiment/FittedDoors.fbx.meta'
for door in experimental_doors:
    pin = experiment[door['leafPivot']['fileID']]['Transform']
    children = [experiment[ref['fileID']]['Transform'] for ref in pin['m_Children']]
    leaf_transform, = (child for child in children if any(
        'BoxCollider' in experiment[ref['component']['fileID']]
        for ref in experiment[child['m_GameObject']['fileID']]['GameObject']['m_Component']))
    leaf = leaf_transform['m_LocalScale']
    label = experiment[door['m_GameObject']['fileID']]['GameObject']['m_Name'].removesuffix(': door')
    labels = {'EntranceDoor': 'front / street', 'Loading service exit': 'load / yard',
              'Workroom hunt door': 'staff / office'}
    frame = experimental_casings[labels.get(label, label)]
    transform_id, mesh_id, _ = [entry['component']['fileID'] for entry in frame['m_Component']]
    mesh = experiment[mesh_id]['MeshFilter']['m_Mesh']
    assert guids[mesh['guid']] == fitted_frames
    assert mesh['fileID'] == (4300002 if abs(pin['m_LocalPosition']['z']) > 0.06 else 4300000)
    opening = experiment[transform_id]['Transform']['m_LocalScale']
    leaves = 2 if 'pairedLeafPivot' in door else 1
    assert abs(opening['x'] * 2 / leaves - leaf['x'] - 0.008) < 0.0001
    assert abs(opening['y'] * 2.4 - leaf['y'] - 0.012) < 0.0001
    if 'lockedBarrier' in door:
        seal = experiment[door['lockedBarrier']['fileID']]['BoxCollider']
        assert not seal['m_IsTrigger'] and not seal['m_Enabled']
        assert experiment[seal['m_GameObject']['fileID']]['GameObject']['m_Layer'] == 2
assert sum(row.get('GameObject', {}).get('m_Name') == 'Meeting stile' for row in experiment.values()) == 3
print('Archive experiment scene, narrower leaves, front chasm states and service pickup passed.')

stair_rails = []
furniture_shadows = []
for block in experiment.values():
    if 'GameObject' not in block:
        continue
    game_object = block['GameObject']
    name = game_object['m_Name']
    if name not in {'Stair A sloping handrail', 'Stair B sloping handrail', 'Furniture shadow silhouette'}:
        continue
    transform, filter_, renderer = [next(iter(experiment[r['component']['fileID']].values()))
                                    for r in game_object['m_Component']]
    if name.endswith('sloping handrail'):
        shaft_half_width = 1.08
        assert abs(transform['m_LocalPosition']['x']) + transform['m_LocalScale']['x'] / 2 < shaft_half_width
        stair_rails.append(name)
    else:
        if not renderer['m_Enabled']:
            assert transform['m_Father']['fileID'] == 800001486
            continue
        assert renderer['m_CastShadows'] == 3 and not renderer['m_ReceiveShadows']
        assert guids[filter_['m_Mesh']['guid']].name == 'ArchiveFurnitureShadows.fbx.meta'
        parent = experiment[transform['m_Father']['fileID']]['Transform']
        visible = experiment[parent['m_GameObject']['fileID']]['GameObject']
        renderers = (experiment[r['component']['fileID']].get('MeshRenderer') for r in visible['m_Component'])
        assert any(mesh and mesh['m_Enabled'] and not mesh['m_CastShadows'] for mesh in renderers)
        furniture_shadows.append(name)
assert stair_rails.count('Stair A sloping handrail') == stair_rails.count('Stair B sloping handrail') == 2
assert len(furniture_shadows) == 14
dressing = experiment[836000002]['MonoBehaviour']
assert dressing['m_EditorClassIdentifier'] == 'Assembly-CSharp::ArchiveFurnishings'
assert guids[dressing['roomMeshes']['guid']].name == 'ArchiveDecemberFurniture.bytes.meta'
assert guids[dressing['furnitureAtlas']['guid']].name == 'ArchiveDecemberFurniture.mat.meta'
# The mesh vertices and furniture colliders are authored in Archive coordinates.
dressing_parent = 836000001
while dressing_parent:
    transform = experiment[dressing_parent]['Transform']
    assert transform['m_LocalPosition'] == {'x': 0, 'y': 0, 'z': 0}, dressing_parent
    assert transform['m_LocalRotation'] == {'x': 0, 'y': 0, 'z': 0, 'w': 1}, dressing_parent
    assert transform['m_LocalScale'] == {'x': 1, 'y': 1, 'z': 1}, dressing_parent
    dressing_parent = transform['m_Father']['fileID']
assert all(not experiment[fid]['MeshRenderer']['m_Enabled'] for fid in (800001528, 800001533, 800001488))
assert all(experiment[fid]['MeshRenderer']['m_Enabled'] for fid in (800001563, 812000623, 812000633, 812000663, 826001468))
assert 827000002 not in experiment
mesh_path = Path(str(guids[dressing['roomMeshes']['guid']])[:-5])
with mesh_path.open('rb') as mesh_file:
    version, group_count = struct.unpack('<ii', mesh_file.read(8))
    assert version == 1 and group_count == 5
    room_names = set()
    for _ in range(group_count):
        name_length = mesh_file.read(1)[0]
        name = mesh_file.read(name_length).decode()
        assert name not in room_names
        room_names.add(name)
        vertex_count, index_count = struct.unpack('<ii', mesh_file.read(8))
        assert vertex_count > 0 and index_count % 3 == 0
        data = mesh_file.read(vertex_count * 32)
        indices = struct.unpack(f'<{index_count}i', mesh_file.read(index_count * 4))
        assert min(indices) >= 0 and max(indices) < vertex_count
        if name == 'Reading kitchen':
            for x, y, z, nx, ny, nz, u, v in struct.iter_unpack('<8f', data):
                assert -10.68 < x < 1.32 and 3.6 < z < 9.6 and 0 <= y < 3.05
                assert 0 < u < 1 and 0 < v < 1
        if name == 'Basement storage and rest':
            for x, y, z, *_ in struct.iter_unpack('<8f', data):
                assert -10.59 < x < 20.43 and 4.89 < z < 19.11 and -3.2 < y < -0.22
    assert {'Reading kitchen', 'Basement storage and rest'}.issubset(room_names)
    assert not mesh_file.read(1)
kitchen_bounds = experiment[800001561]['Transform']
varied_setup = experiment[50010005]['MonoBehaviour']
sites = varied_setup['archiveReserveSites']
assert not varied_setup['reservePositions'] and len(sites) > len(catalog['equipment'])
assert sum(site['established'] for site in sites) == len(catalog['equipment'])
assert len({tuple(site['position'].values()) for site in sites}) == len(sites)
assert all((site['position']['y'] < -1) == (site['zone'] == 3) for site in sites)
assert sum(site['zone'] == 1 for site in sites) >= 3 and sum(site['zone'] == 3 for site in sites) >= 3
kitchen_reserves = [site['position'] for site in sites[:3]]
for reserve in kitchen_reserves:
    for axis in ('x', 'z'):
        offset = reserve[axis] - kitchen_bounds['m_LocalPosition'][axis]
        assert abs(offset) < kitchen_bounds['m_LocalScale'][axis] / 2
    assert reserve['y'] > 0.8
print('Reading kitchen mesh, December furnishings and workroom equipment reserves passed.')

for archive_scene in (archive, experiment):
    roof_mesh = archive_scene[828000002]['MeshFilter']['m_Mesh']
    assert guids[roof_mesh['guid']].name == 'ArchivePitchedRoof.fbx.meta'
    for renderer in (75300073, 75300083, 75300093):
        assert not archive_scene[renderer]['MeshRenderer']['m_Enabled']
        assert archive_scene[renderer+1]['BoxCollider']['m_Enabled']
street = scene_objects(assets / 'ArchivePresentation/ArchiveArrivalStreet.prefab')
for fid, sign in ((100011, -1), (100211, 1)):
    road = street[fid]['Transform']
    distance = sign * road['m_LocalPosition']['z']
    half_length = road['m_LocalScale']['z'] / 2
    assert distance - half_length <= 21 and distance + half_length >= 200

def horizontal_bounds(transform):
    p, s, q = (transform[field] for field in ('m_LocalPosition', 'm_LocalScale', 'm_LocalRotation'))
    assert q['x'] == q['z'] == 0
    cosine, sine = abs(1 - 2 * q['y'] ** 2), abs(2 * q['y'] * q['w'])
    half_x = (cosine * s['x'] + sine * s['z']) / 2
    half_z = (sine * s['x'] + cosine * s['z']) / 2
    return p['x'] - half_x, p['x'] + half_x, p['z'] - half_z, p['z'] + half_z

def overlaps(a, b):
    return min(a[1], b[1]) - max(a[0], b[0]) > 1e-5 and min(a[3], b[3]) - max(a[2], b[2]) > 1e-5

def archive_footprint(scene, slab_root, curb):
    slabs = [horizontal_bounds(scene[child['fileID']]['Transform'])
             for child in scene[slab_root]['Transform']['m_Children']]
    # Curb yaw -90° puts street-local +X north and +Z west in the scene.
    return (min(s[2] for s in slabs) - curb['z'], max(s[3] for s in slabs) - curb['z'],
            curb['x'] - max(s[1] for s in slabs), curb['x'] - min(s[0] for s in slabs))

street_meshes = []
for ref in street[100001]['Transform']['m_Children']:
    transform = street[ref['fileID']]['Transform']
    obj = street[transform['m_GameObject']['fileID']]['GameObject']
    components = [street[entry['component']['fileID']] for entry in obj['m_Component']]
    if any(c.get('MeshRenderer', {}).get('m_Enabled') for c in components):
        mesh, = [c['MeshFilter']['m_Mesh'] for c in components if 'MeshFilter' in c]
        street_meshes.append((obj['m_Name'], mesh['fileID'], horizontal_bounds(transform)))

# The surroundings may overlap the ground floor slab perimeter, but may
# never intersect the basement and the shafts beneath it.
for archive_scene in (archive, experiment):
    curb = archive_scene[75400021]['Transform']
    assert abs(curb['m_LocalRotation']['y'] + 0.7071068) < 1e-6
    assert curb['m_LocalEulerAnglesHint']['y'] == -90
    ground_floor = archive_footprint(archive_scene, 800000014, curb['m_LocalPosition'])
    basement = archive_footprint(archive_scene, 800000024, curb['m_LocalPosition'])
    for name, mesh_id, bounds in street_meshes:
        interior = basement if mesh_id == 10202 else ground_floor
        assert not overlaps(bounds, interior), f'{name} intersects the Archive'
    for fid in (835000002, 835000012, 835000022, 835000032, 835000042):
        assert archive_scene[fid]['MeshFilter']['m_Mesh']['fileID'] == 10202

foundations = [bounds for name, mesh_id, bounds in street_meshes
               if name.startswith('Village ground ') and mesh_id == 10202]
assert len(foundations) == 4
assert not any(overlaps(a, b) for a, b in combinations(foundations, 2))
for x in (-309.99, -25, 0, 17.34, 31.96, 309.99):
    assert any(x0 < x < x1 and z0 <= -310 and z1 >= 310 for x0, x1, z0, z1 in foundations)
for z in (-309.99, -20.63, 10.79, 309.99):
    assert any(x0 <= 17.35 and x1 >= 31.95 and z0 < z < z1 for x0, x1, z0, z1 in foundations)

for stair in ('A', 'B'):
    treads = {}
    for data in experiment.values():
        obj = data.get('GameObject', {})
        match = re.fullmatch(rf'Stair {stair} tread (\d\d)', obj.get('m_Name', ''))
        if match:
            components = [experiment[c['component']['fileID']] for c in obj['m_Component']]
            transform, = [c['Transform'] for c in components if 'Transform' in c]
            assert any(c.get('MeshRenderer', {}).get('m_Enabled') for c in components)
            treads[int(match[1])] = transform['m_LocalPosition']
    assert treads.keys() == set(range(1, 15))
    for first, second in zip(range(1, 14), range(2, 15)):
        assert treads[first]['z'] < treads[second]['z'] and treads[first]['y'] > treads[second]['y']
print('Street and façades clear of the Archive, basement stair treads, barriers, roof and breaker shell passed.')
print('Archive experiment indoor shadowing, railing clearance and furniture shadow meshes passed.')

layout_path = assets / 'ArchivePresentation/Experiment/Rooms/ArchiveRoomDressing.prefab'
layout = scene_objects(layout_path)
for root_id in (101001, 102001, 103001):
    children = layout[root_id]['Transform']['m_Children']
    assert len(children) >= 3
    for child in children:
        transform_id = child['fileID']
        mesh_id = transform_id + 1
        renderer_id = mesh_id + 1
        assert guids[layout[mesh_id]['MeshFilter']['m_Mesh']['guid']].exists()
        assert layout[renderer_id]['MeshRenderer']['m_Enabled']
for archive_scene in (archive, experiment):
    prefab_ref = archive_scene[838000040]['PrefabInstance']['m_SourcePrefab']
    assert guids[prefab_ref['guid']] == layout_path.with_suffix('.prefab.meta')
    assert {'fileID': 838000040} in archive_scene[9223372036854775807]['SceneRoots']['m_Roots']
    for scene_id, anchor_id in ((810000301, 104011), (800001416, 104021)):
        prop = archive_scene[scene_id]['Transform']
        marker = layout[anchor_id]['Transform']
        for field in ('m_LocalPosition', 'm_LocalRotation', 'm_LocalScale'):
            assert prop[field] == marker[field]
    nav_refs = archive_scene[1971981892]['MonoBehaviour']
    for field in ('geometry', 'nonWalkableGeometry'):
        assert {810000304, 839000004, 839000014, 839000024} <= {ref['fileID'] for ref in nav_refs[field]}
    guard = archive_scene[800001079]['Transform']
    shelf = archive_scene[800001416]['Transform']
    assert horizontal_bounds(shelf)[0] - horizontal_bounds(guard)[1] > 1.35
    assert archive_scene[839000034]['BoxCollider']['m_Enabled']
    for fid in (839000000, 839000010, 839000020, 839000030):
        mesh_ref = archive_scene[fid + 2]['MeshFilter']['m_Mesh']
        renderer = archive_scene[fid + 3]['MeshRenderer']
        assert guids[mesh_ref['guid']].name == 'ArchiveReadingPartition.fbx.meta'
        assert renderer['m_Enabled'] and archive_scene[fid + 4]['BoxCollider']['m_Enabled']
        finish = 'ArchiveWallFinish.mat.meta' if archive_scene is experiment else 'ArchiveWallFinishes.mat.meta'
        assert guids[renderer['m_Materials'][0]['guid']].name == finish
    left = horizontal_bounds(archive_scene[839000001]['Transform'])
    right = horizontal_bounds(archive_scene[839000011]['Transform'])
    assert abs(right[0] - left[1] - 2.16) < 1e-5
    area = 0
    for fid in (1314804768, 839000062, 839000072):
        size = archive_scene[fid]['BoxCollider']['m_Size']
        area += size['x'] * size['z']
    assert abs(area - 67.92) < 1e-5
print('Archive reading room partition, portal, room area and stair-side aisle clearance passed.')

props_meta = assets / 'ArchivePresentation/Experiment/Rooms/ArchiveBlockoutProps.fbx.meta'
props_importer = yaml.safe_load(props_meta.read_text())['ModelImporter']
prop_meshes = {entry['first'][43]: entry['second'] for entry in props_importer['internalIDToNameTable']}
case_materials = ('DispatchWood', 'DispatchBrass', 'DispatchBlack', 'Windshield', 'ArchiveDetails')
for archive_scene in (archive, experiment):
    props = {
        75000032: ('DispatchDeskPhone', ('ArchiveDeskPhone',)),
        800001437: ('RestorationTrolley', ('ArchiveDetails', 'DispatchSteel', 'DispatchRubber')),
        800001462: ('TallExhibitionCase', case_materials),
        800001467: ('LongExhibitionCase', case_materials),
    }
    if archive_scene is experiment:
        props[826001467] = ('ExhibitionIslandPlinth', ('DispatchWood', 'DispatchBrass'))
    else:
        props[800001517] = ('ShowerDrainTray', ('DispatchBlack', 'DispatchSteel', 'ArchiveUtilityTile'))
    for fid, (name, materials) in props.items():
        mesh_ref = archive_scene[fid]['MeshFilter']['m_Mesh']
        renderer = archive_scene[fid + 1]['MeshRenderer']
        assert guids[mesh_ref['guid']] == props_meta and prop_meshes[mesh_ref['fileID']] == name
        assert renderer['m_Enabled']
        assert tuple(guids[mat['guid']].name for mat in renderer['m_Materials']) == tuple(
            name + '.mat.meta' for name in materials)
    assert archive_scene[75000031]['Transform']['m_Father']['fileID'] == 50030051
    assert archive_scene[75000034]['BoxCollider']['m_Enabled']
    assert archive_scene[50030055]['MonoBehaviour']['m_EditorClassIdentifier'] == 'Assembly-CSharp::ArchiveRouteInteraction'
    assert not archive_scene[800001453]['MeshRenderer']['m_Enabled']
    assert archive_scene[800001454]['BoxCollider']['m_Enabled']
    for fid in (837000002, 837000012, 837000022):
        crate = archive_scene[fid]['MeshFilter']['m_Mesh']
        assert guids[crate['guid']].name == 'ArchiveWoodenCrate.fbx.meta'
    for fid in (1731972681, 1803711666, 2097593006, 800001547):
        assert archive_scene[fid]['MeshFilter']['m_Mesh'] == experiment[fid]['MeshFilter']['m_Mesh']
assert not archive[800001533]['MeshRenderer']['m_Enabled'] and archive[800001534]['BoxCollider']['m_Enabled']
assert archive[812000783]['MeshRenderer']['m_Enabled'] and not archive[800001523]['MeshRenderer']['m_Enabled']
print('Archive props, display materials, dispatch phone and collision-only crate blocks passed.')

assert archive[route['entryThreshold']['fileID']]['BoxCollider']['m_IsTrigger']
assert archive[1277915012]['Transform']['m_LocalPosition']['z'] < -3
assert archive[route['curb']['fileID']]['Transform']['m_LocalPosition']['z'] < -3
clip = Path(str(guids[route['dispatchReply']['guid']])[:-5])
with wave.open(str(clip), 'rb') as stream:
    assert (stream.getnchannels(), stream.getsampwidth(), stream.getframerate()) == (1, 2, 24000)
    assert stream.getframerate() < stream.getnframes() < 5 * stream.getframerate()

rooms = {ref['fileID']: archive_component(ref['fileID']) for ref in archive_component(513613254)['rooms']}
neighbors = {fid: {ref['fileID'] for ref in room['connectedRooms']} for fid, room in rooms.items()}
for fid, room in rooms.items():
    assert room['checkHeight'] and neighbors[fid]
    assert all(fid in neighbors[target] for target in neighbors[fid]), room['roomName']
assert {'Санузел', 'Душевая', 'Фотолаборатория', 'Мастерская'} <= {room['roomName'] for room in rooms.values()}
assert not any(room['roomName'] == 'Рабочая комната' for room in rooms.values())


def archive_transform(component_id):
    component = next(iter(archive[component_id].values()))
    owner = archive[component['m_GameObject']['fileID']]['GameObject']
    return archive[owner['m_Component'][0]['component']['fileID']]['Transform']


room_heights = {fid: archive_transform(fid)['m_LocalPosition']['y'] for fid in rooms}
stair_links = [(fid, other) for fid in rooms for other in neighbors[fid]
               if room_heights[fid] == 0 and room_heights[other] < 0]
assert {(rooms[upper]['roomName'], rooms[lower]['roomName']) for upper, lower in stair_links} == {
    ('Архивные фонды', 'Кладовая'), ('Погрузочная', 'Техотсек'),
}
for disabled in stair_links:
    reached = set()
    pending = [50001003]
    while pending:
        current = pending.pop()
        if current in reached:
            continue
        reached.add(current)
        pending.extend(target for target in neighbors[current] if {current, target} != set(disabled))
    assert reached == rooms.keys(), f'Alternate stair route disconnected: {disabled}'

nav = archive_component(1971981892)
nav_geometry = {ref['fileID'] for ref in nav['geometry']}
nav_floors = {ref['fileID'] for ref in nav['additionalSaltFloors']}
nav_obstructions = {ref['fileID'] for ref in nav['nonWalkableGeometry']}
assert nav_floors | nav_obstructions == nav_geometry and nav_floors.isdisjoint(nav_obstructions)
assert {75300034, 75300044, 66000014}.isdisjoint(nav_geometry)
assert {65000114, 72000114, 842000114}.issubset({ref['fileID'] for ref in nav['movingObstacles']})
assert archive_component(72000003)['door'] == {'fileID': 72000102}

ramps = []
clear_span = {}
for data in archive.values():
    if 'GameObject' not in data:
        continue
    game_object = data['GameObject']
    name = game_object['m_Name']
    if name not in {'Stair A - walkable ramp', 'Stair B - walkable ramp'} and not name.endswith(': lintel'):
        continue
    ids = [part['component']['fileID'] for part in game_object['m_Component']]
    transform = archive[ids[0]]['Transform']
    collider, = [component for component in ids if 'BoxCollider' in archive[component]]
    dimensions = transform['m_LocalScale']
    if name.endswith(': lintel'):
        assert collider not in nav_geometry
        clear_span[name] = max(dimensions['x'], dimensions['z'])
    else:
        assert collider in nav_floors and dimensions['x'] >= 2.1
        assert 31 < transform['m_LocalEulerAnglesHint']['x'] < 36
        ramps.append(name)
assert clear_span.pop('Supply closet: lintel') == 1.66
assert len(clear_span) == 24 and min(clear_span.values()) >= 1.95
assert len(ramps) == 2
def validate_room_fixture(scene, spot_id, spill_id, glow_id, powered):
    spot, spill = (scene[fid]['Light'] for fid in (spot_id, spill_id))
    diffuser = scene[glow_id]['MeshRenderer']
    assert spot['m_Enabled'] == spill['m_Enabled'] == diffuser['m_Enabled'] == powered
    assert spot['m_Type'] == 0 and spot['m_Shadows']['m_Type'] == 2
    assert spill['m_Type'] == 2 and spill['m_Shadows']['m_Type'] == 0
    assert 0 < spill['m_Intensity'] < 1.6 and spill['m_Range'] <= 2
    assert scene[spill['m_GameObject']['fileID']]['GameObject']['m_IsActive']
    assert not diffuser['m_CastShadows']
    material, = diffuser['m_Materials']
    assert guids[material['guid']] == assets / 'ArchivePresentation/ArchiveLitDiffuser.mat.meta'
    if glow_id in (801000323, 801000423):
        return  # The chandelier uses its bulb mesh.
    lens = scene[glow_id - 2]['Transform']
    housing = scene[glow_id - 12]['Transform']
    lens_top = lens['m_LocalPosition']['y'] + lens['m_LocalScale']['y'] / 2
    housing_bottom = housing['m_LocalPosition']['y'] - housing['m_LocalScale']['y'] / 2
    assert 0 < lens_top - housing_bottom < 0.008
    expected_mesh = 10207 if glow_id == 839000123 else 10202
    assert scene[glow_id - 1]['MeshFilter']['m_Mesh']['fileID'] == expected_mesh
    spill_position = scene[spill_id - 1]['Transform']['m_LocalPosition']
    assert 0 < lens['m_LocalPosition']['y'] - spill_position['y'] < .20

beam_renderers = set(range(842001003, 842001214, 10))
mote_renderers = set(range(842002003, 842002214, 10))
dust_renderers = beam_renderers | mote_renderers
for archive_scene in (archive, experiment):
    switches = archive_scene[66000102]['MonoBehaviour']['roomLights']
    assert len(switches) == 14
    local_switches = {844000042, 844000142, 844000242}
    assert local_switches <= {ref['fileID'] for ref in switches}
    used_lights, used_glows = set(), set()
    for light_ref in switches:
        switch = archive_scene[light_ref['fileID']]['MonoBehaviour']
        assert switch['circuit'] == {'fileID': 68000005}
        lights = [lamp['fileID'] for lamp in (switch['targetLight'], *switch['additionalLights'])]
        spots = [fid for fid in lights if archive_scene[fid]['Light']['m_Type'] == 0]
        spills = [fid for fid in lights if archive_scene[fid]['Light']['m_Type'] == 2]
        renderers = {glow['fileID'] for glow in switch['fixtureGlows']}
        glows = [glow['fileID'] for glow in switch['fixtureGlows'] if glow['fileID'] not in dust_renderers]
        assert len(spots) == len(spills) == len(glows) and len(lights) == len(spots) + len(spills)
        assert len(renderers & beam_renderers) == len(renderers & mote_renderers) == len(spots)
        assert used_lights.isdisjoint(lights) and used_glows.isdisjoint(glows)
        used_lights.update(lights)
        used_glows.update(glows)
        for spot, spill, glow in zip(spots, spills, glows):
            validate_room_fixture(archive_scene, spot, spill, glow, False)
    validate_room_fixture(archive_scene, 68000022, 802000152, 801001523, True)
    assert archive_scene[410087040]['Light']['m_Enabled']
    assert {68000022, 802000152, 410087040}.isdisjoint(used_lights)
print('Archive light switches, visible diffusers, soft spots and ceiling spill passed.')
monitor = archive_component(75500120)
assert monitor['viewpoints'] == [{'fileID': 75500101}, {'fileID': 75500111}]
infrared = archive[monitor['infraredLight']['fileID']]['Light']
assert infrared['m_Type'] == 0 and not infrared['m_Enabled'] and infrared['m_Shadows']['m_Type'] == 1
night_material = guids[monitor['nightVisionMaterial']['guid']]
assert night_material == assets / 'ArchivePresentation/ArchiveNightVision.mat.meta'
night_shader = yaml.safe_load(night_material.with_suffix('').read_text().split('\n', 3)[3])['Material']['m_Shader']
assert guids[night_shader['guid']] == assets / 'ArchivePresentation/ArchiveNightVision.shader.meta'
near_fill = archive[801002102]['Light']
assert near_fill['m_Enabled'] and near_fill['m_Range'] < 3 and near_fill['m_Shadows']['m_Type'] == 0
assert archive_transform(801002102)['m_Father'] == {'fileID': 330585546}

ghost_visual = archive_component(75500520)
assert ghost_visual['m_EditorClassIdentifier'] == 'Assembly-CSharp::GhostModelVisual'
assert ghost_visual['m_GameObject'] == {'fileID': 513613253}
assert archive_component(513613265)['visible'], 'Keep the debug silhouette available as fallback.'
ghost_assets = assets / 'PhasmaGhost'
map_slots = {'_BaseMap': 'BaseColor', '_BumpMap': 'Normal', '_MetallicGlossMap': 'Mask', '_OcclusionMap': 'Mask'}
for name in ('Skin', 'Clothes', 'Shoes', 'Eyes', 'Hair'):
    mat_ref = ghost_visual[name.lower()]
    path = ghost_assets / 'Materials' / f'{name}.mat'
    assert mat_ref['fileID'] == 2100000 and guids[mat_ref['guid']] == path.with_suffix('.mat.meta')
    material_text = path.read_text().split('--- !u!21 &2100000\n', 1)[1]
    maps = yaml.safe_load(material_text)['Material']['m_SavedProperties']['m_TexEnvs']
    for slot, suffix in map_slots.items():
        ref = next(mapping[slot]['m_Texture'] for mapping in maps if slot in mapping)
        assert ref['fileID'] == 2800000
        assert guids[ref['guid']] == ghost_assets / 'Textures' / f'{name}_{suffix}.png.meta'
    for suffix in ('BaseColor', 'Normal', 'Mask'):
        texture_importer = yaml.safe_load((ghost_assets / 'Textures' / f'{name}_{suffix}.png.meta').read_text())['TextureImporter']
        assert texture_importer['textureType'] == (1 if suffix == 'Normal' else 0)
        assert texture_importer['mipmaps']['sRGBTexture'] == (1 if suffix == 'BaseColor' else 0)
        android = next(platform for platform in texture_importer['platformSettings'] if platform['buildTarget'] == 'Android')
        assert android['overridden'] and android['maxTextureSize'] == 1024
runtime_ghost = ghost_assets / 'Resources/PhasmaGhost'
ghost_fbx = [runtime_ghost / 'PhasmaGhost.fbx']
ghost_fbx += [runtime_ghost / 'Animations' / f'PhasmaGhost@{clip}.fbx' for clip in ('Idle', 'Walk_InPlace', 'Chase_InPlace')]
ghost_fbx += [ghost_assets / 'RootMotion' / f'PhasmaGhost@{clip}.fbx' for clip in ('Walk_RootMotion', 'Chase_RootMotion')]
for path in ghost_fbx:
    with path.open('rb') as stream:
        assert stream.read(18) == b'Kaydara FBX Binary', path
    assert path.with_suffix('.fbx.meta').exists()
print('Archive ghost attachment, five imported materials and six FBX assets passed.')

assert ghost_visual['appearance'] == 0, 'ArchiveInvestigation uses the original Skrutka rig and clips.'
[experiment_ghost] = [obj['MonoBehaviour'] for obj in experiment.values() if
    obj.get('MonoBehaviour', {}).get('m_EditorClassIdentifier') == 'Assembly-CSharp::GhostModelVisual']
assert experiment_ghost['izlomAppearance'] == ghost_visual['izlomAppearance']
assert experiment_ghost['flickerDuringHunt'] and not experiment[513613265]['MonoBehaviour']['visible']
assert experiment[513613256]['MonoBehaviour']['interactionRadius'] == 4
assert archive_component(513613256)['interactionRadius'] == 2.5
assert guids[experiment_ghost['archiveMonsterAppearance']['guid']].name == 'ArchiveMonsterAppearance.asset.meta'
monster = assets / 'ArchivePresentation/Experiment/Monster/Resources/ArchiveMonster/ArchiveMonster.fbx'
for take in (b'Idle', b'Walk_InPlace', b'Chase_InPlace'):
    assert take in monster.read_bytes(), take
izlom_assets = assets / 'Izlom'
appearance_ref = ghost_visual['izlomAppearance']
appearance_path = izlom_assets / 'IzlomAppearance.asset'
assert appearance_ref['fileID'] == 11400000
assert guids[appearance_ref['guid']] == appearance_path.with_suffix('.asset.meta')
appearance = yaml.safe_load(appearance_path.read_text().split('\n', 3)[3])['MonoBehaviour']
assert guids[appearance['m_Script']['guid']] == assets / 'Scripts/Ghost/GhostAppearance.cs.meta'
assert appearance['modelResource'] == 'Izlom/Izlom' and appearance['walkSpeed'] == 0.44 and appearance['chaseSpeed'] == 1.22
model = izlom_assets / 'Resources' / f"{appearance['modelResource']}.fbx"
izlom_fbx = model.read_bytes()
assert izlom_fbx.startswith(b'Kaydara FBX Binary'), model
assert all(take in izlom_fbx for take in (b'|Idle', b'|Walk_InPlace', b'|Chase_InPlace', b'|Grab_Lift', b'|Grab_Impact', b'Grip_R'))
assert model.with_suffix('.fbx.meta').is_file()
material = izlom_assets / 'IzlomSurface.mat'
assert appearance['material']['fileID'] == 2100000
assert guids[appearance['material']['guid']] == material.with_suffix('.mat.meta')
material_text = material.read_text().split('--- !u!21 &2100000\n', 1)[1]
izlom_maps = yaml.safe_load(material_text)['Material']['m_SavedProperties']['m_TexEnvs']
for slot, suffix in map_slots.items():
    ref = next(mapping[slot]['m_Texture'] for mapping in izlom_maps if slot in mapping)
    texture_name = 'URP_Mask' if suffix == 'Mask' else suffix
    texture = izlom_assets / 'Textures' / f'Izlom_{texture_name}.png'
    metadata = texture.with_suffix('.png.meta')
    assert ref['fileID'] == 2800000 and guids[ref['guid']] == metadata
    with texture.open('rb') as stream:
        assert struct.unpack('>II', stream.read(24)[16:24]) == (4096, 4096)
    importer = yaml.safe_load(metadata.read_text())['TextureImporter']
    assert importer['textureType'] == (1 if suffix == 'Normal' else 0)
    assert importer['mipmaps']['sRGBTexture'] == (1 if suffix == 'BaseColor' else 0)
    assert importer['maxTextureSize'] == 2048
    if suffix == 'Mask':
        assert importer['alphaUsage'] == 1
    android = next(platform for platform in importer['platformSettings'] if platform['buildTarget'] == 'Android')
    assert android['overridden'] and android['maxTextureSize'] == 1024
print('Archive appearance selection, revised Izlom FBX takes and URP atlas references passed.')

for scene in (hub, main, archive):
    player_body = scene[1277915039]['MonoBehaviour']
    assert player_body['m_GameObject'] == {'fileID': 1277915010}
    assert player_body['viewCamera'] == {'fileID': 330585545}
    assert guids[player_body['m_Script']['guid']] == assets / 'Scripts/Player/PlayerBodyVisual.cs.meta'
layers = yaml.safe_load((root / 'ProjectSettings/TagManager.asset').read_text().split('\n', 3)[3])['TagManager']['layers']
assert layers[8] == 'PlayerHead'
worker = assets / 'PhasmaInvestigator'
worker_model = worker / 'Resources/PhasmaInvestigator/Phasma_Investigator.fbx'
worker_fbx = worker_model.read_bytes()
assert worker_fbx.startswith(b'Kaydara FBX Binary')
assert all(name in worker_fbx for name in (b'|Stand_LookDown', b'|Crouch_LookDown', b'Socket_Device_R', b'WatchScreen'))
remaps = yaml.safe_load(worker_model.with_suffix('.fbx.meta').read_text())['ModelImporter']['externalObjects']
assert {row['first']['name'] for row in remaps} == {
    'Clothes', 'Skin', 'Shoes', 'Hair', 'Eyes', 'WatchCase', 'WatchStrap', 'WatchHardware', 'WatchScreen',
}
for row in remaps:
    name = row['first']['name']
    path = worker / 'Materials' / f'{name}.mat'
    assert row['second']['fileID'] == 2100000 and guids[row['second']['guid']] == path.with_suffix('.mat.meta')
    if name.startswith('Watch'):
        continue
    material = yaml.safe_load(path.read_text().split('--- !u!21 &2100000\n', 1)[1])['Material']
    for slot, suffix in map_slots.items():
        ref = next(mapping[slot]['m_Texture'] for mapping in material['m_SavedProperties']['m_TexEnvs'] if slot in mapping)
        assert ref['fileID'] == 2800000 and guids[ref['guid']] == worker / 'Textures' / f'{name}_{suffix}.png.meta'
print('Investigator body, pose takes, material remaps and all three camera references passed.')

for scene in (main, archive):
    uv_root = scene[1964078701]['Transform']
    uv_visual = scene[1731972678]['Transform']
    assert uv_visual['m_Father'] == {'fileID': 1964078701}
    assert {'fileID': 1731972678} in uv_root['m_Children']
    assert uv_visual['m_LocalPosition'] == {'x': 0, 'y': 0, 'z': 0}, 'UV mesh must follow the pickup pivot.'
    assert uv_visual['m_LocalScale'] == {'x': 1, 'y': 1, 'z': 1}
    assert scene[1731972680]['MeshRenderer']['m_Enabled'] == 1
    assert scene[1964078700]['BoxCollider']['m_Enabled'] == 1 and scene[1731972679]['BoxCollider']['m_Enabled'] == 0
    lamp_mesh = scene[1988192542]['MeshFilter']['m_Mesh']
    lamp_material, = scene[1988192541]['MeshRenderer']['m_Materials']
    assert lamp_mesh['fileID'] == 4300000
    assert guids[lamp_mesh['guid']] == assets / 'ArchivePresentation/ArchiveFlashlight.fbx.meta'
    assert guids[lamp_material['guid']] == assets / 'ArchivePresentation/ArchiveFlashlight.mat.meta'
    assert scene[1988192543]['Transform']['m_LocalScale'] == {'x': 1, 'y': 1, 'z': 1}
    assert scene[1988192540]['BoxCollider']['m_Size'] == {'x': 0.102, 'y': 0.058, 'z': 0.232}
    assert scene[2119050673]['Transform']['m_LocalPosition']['z'] > 0.115
    assert scene[1988192544]['MonoBehaviour']['flashlightLight'] == {'fileID': 2119050675}
for mesh_id, suffix in ((801000312, 'Chandelier'), (801000412, 'Chandelier'),
                        (801000322, 'ChandelierGlow'), (801000422, 'ChandelierGlow'),
                        (801002022, 'StreetLantern'), (801002032, 'StreetLanternGlow')):
    fixture_mesh = archive[mesh_id]['MeshFilter']['m_Mesh']
    assert fixture_mesh['fileID'] == 4300000
    assert guids[fixture_mesh['guid']] == assets / f'ArchivePresentation/Archive{suffix}.fbx.meta'
print('Textured flashlight, fitted pickup collider, lens beam and Archive fixture meshes passed.')

workroom_assets = assets / 'ArchiveWorkroom'
for mesh_id, renderer_id, name in (
    (800001562, 800001563, 'ArchiveMetalDesk'),
    (800002102, 800002103, 'ArchiveSteelShelf'),
    (800002107, 800002108, 'ArchiveBrassCandle'),
):
    renderer = archive[renderer_id]['MeshRenderer']
    material_ref, = renderer['m_Materials']
    material_path = workroom_assets / (name + '.mat')
    assert guids[material_ref['guid']] == material_path.with_suffix('.mat.meta')
    material = yaml.safe_load(material_path.read_text().split('--- !u!21 &2100000\n', 1)[1])['Material']
    maps = material['m_SavedProperties']['m_TexEnvs']
    for slot, suffix in (('_BaseMap', '_Albedo.jpg'), ('_BumpMap', '_Normal.png'), ('_MetallicGlossMap', '_MetalSmooth.png')):
        tex = next(m[slot]['m_Texture'] for m in maps if slot in m)
        meta = guids[tex['guid']]
        assert meta == workroom_assets / 'Textures' / (name + suffix + '.meta')
        importer = yaml.safe_load(meta.read_text())['TextureImporter']
        android = next(s for s in importer['platformSettings'] if s['buildTarget'] == 'Android')
        assert android['overridden'] and android['maxTextureSize'] <= 1024
    mesh_ref = archive[mesh_id]['MeshFilter']['m_Mesh']
    assert mesh_ref['fileID'] == 4300000
    assert guids[mesh_ref['guid']] == workroom_assets / (name + '.fbx.meta')
assert archive[800001564]['BoxCollider']['m_Size'] == {'x': 1, 'y': 1, 'z': 1}
assert archive[800002104]['BoxCollider']['m_Enabled'] == 1
print('Archive workroom prop mesh, material, texture-size and collider references passed.')

surface_model = workroom_assets / 'ArchiveSurfaceMeshes.fbx'
surface_meta = surface_model.with_suffix('.fbx.meta')
surface_guid = re.search(r'^guid: (\w+)', surface_meta.read_text(), re.M)[1]
surface_import = yaml.safe_load(surface_meta.read_text())['ModelImporter']
submeshes = {row['first'][43]: row['second'] for row in surface_import['internalIDToNameTable']}
surface_filters = [obj['MeshFilter'] for obj in archive.values() if 'MeshFilter' in obj
                   and obj['MeshFilter']['m_Mesh'].get('guid') == surface_guid]
assert len(surface_filters) == 254 and len(submeshes) == 268
surface_owners = {obj['m_GameObject']['fileID'] for obj in surface_filters}
for group_id, expected_count in ((800000016, 112), (800000026, 31)):
    walls = {archive[ref['fileID']]['Transform']['m_GameObject']['fileID']
             for ref in archive[group_id]['Transform']['m_Children']}
    if group_id == 800000016:
        walls -= {839000000, 839000010, 839000020, 839000030, 840000000, 840000010, 840000020}
        assert 800000573 in walls and walls - {800000573} <= surface_owners
    else:
        assert walls <= surface_owners
    assert len(walls) == expected_count, 'Every wall and header needs a finish.'
    for wall in walls:
        colliders = [archive[ref['component']['fileID']]['BoxCollider'] for ref in archive[wall]['GameObject']['m_Component']
                     if 'BoxCollider' in archive[ref['component']['fileID']]]
        assert len(colliders) == 1 and colliders[0]['m_Enabled']
        renderer, = (archive[ref['component']['fileID']]['MeshRenderer'] for ref in archive[wall]['GameObject']['m_Component']
                     if 'MeshRenderer' in archive[ref['component']['fileID']])
        material_ref, = renderer['m_Materials']
        assert guids[material_ref['guid']] == workroom_assets / 'ArchiveWallFinishes.mat.meta'
assert all(object_id not in archive for object_id in range(800002110, 800002114)), 'Brick test overlay must be removed.'
surface_materials = set()
for mesh_filter in surface_filters:
    owner = mesh_filter['m_GameObject']['fileID']
    assert submeshes[mesh_filter['m_Mesh']['fileID']] == f'Finish_{owner}'
    components = [archive[ref['component']['fileID']] for ref in archive[owner]['GameObject']['m_Component']]
    renderer, = (obj['MeshRenderer'] for obj in components if 'MeshRenderer' in obj)
    material_ref, = renderer['m_Materials']
    surface_materials.add(guids[material_ref['guid']])
assert workroom_assets / 'ArchiveWallFinishes.mat.meta' in surface_materials
used_packs = set()
for material_meta in surface_materials:
    material_path = material_meta.with_suffix('')
    assert material_path.parent == workroom_assets
    material = yaml.safe_load(material_path.read_text().split('--- !u!21 &2100000\n', 1)[1])['Material']
    assert material['m_Shader']['guid'] == '933532a4fcc9baf4fa0491de14d08ed7'
    maps = material['m_SavedProperties']['m_TexEnvs']
    for slot, suffix in (('_BaseMap', '_Albedo.jpg'), ('_BumpMap', '_Normal.png')):
        tex = next(m[slot]['m_Texture'] for m in maps if slot in m)
        meta = guids[tex['guid']]
        assert meta.parent == workroom_assets / 'Textures' and meta.name.endswith(suffix + '.meta')
        importer = yaml.safe_load(meta.read_text())['TextureImporter']
        android = next(s for s in importer['platformSettings'] if s['buildTarget'] == 'Android')
        limit = 2048 if material_path.stem in ('ArchiveBrick', 'ArchiveWallFinishes') else 1024
        assert importer['maxTextureSize'] <= limit and importer['mipmaps']['enableMipMap']
        assert android['overridden'] and android['maxTextureSize'] <= 1024
        used_packs.add(meta.name.removesuffix(suffix + '.meta'))
    if material_path.stem != 'ArchiveBrick':
        assert next(m['_MetallicGlossMap']['m_Texture'] for m in maps if '_MetallicGlossMap' in m) == {'fileID': 0}
assert used_packs == {f'Archive{family}' for family in (
    'WallFinishes', 'Concrete', 'Stone', 'Floorboards', 'UtilityTile', 'Plaster')}
print('Original Archive walls and headers share the room finish atlas.')

weathering = assets / 'ArchivePresentation/Experiment/Weathering'
wear_prefab = weathering / 'ArchiveWeathering.prefab'
wear_objects = scene_objects(wear_prefab)
wear_meshes = {}
for filename in ('ArchiveWeatheredProps.fbx', 'ArchiveWeatheredStructure.fbx', 'ArchiveFittings.fbx'):
    model = weathering / filename
    meta = model.with_suffix('.fbx.meta')
    importer = yaml.safe_load(meta.read_text())['ModelImporter']
    names = {row['first'][43]: row['second'] for row in importer['internalIDToNameTable']}
    contents = model.read_bytes()
    assert all(name.encode() + b'\0\1Geometry' in contents for name in names.values())
    wear_meshes[meta] = names.keys()

ceiling = wear_objects[101144]['BoxCollider']
assert ceiling['m_Enabled'] and not ceiling['m_IsTrigger']
assert abs(ceiling['m_Center']['y'] - ceiling['m_Size']['y'] / 2 - 2.69) < 1e-5
assert 102150 not in wear_objects
assert wear_objects[101111]['Transform']['m_LocalPosition']['z'] < -3.2
assert 102080 not in wear_objects and 104040 not in wear_objects
for window in (105000, 105020, 105040):
    frame = wear_objects[window + 2]['MeshFilter']['m_Mesh']
    glass = wear_objects[window + 12]['MeshFilter']['m_Mesh']
    assert frame['fileID'] == 4300000 and glass['fileID'] == 4300002
    assert guids[frame['guid']] == guids[glass['guid']] == weathering / 'ArchiveFittings.fbx.meta'

projectors = [item['MonoBehaviour'] for item in wear_objects.values() if 'MonoBehaviour' in item]
assert len(projectors) == 13
for projector in projectors:
    assert projector['m_Script']['guid'] == '0777d029ed3dffa4692f417d4aba19ca'
    assert guids[projector['m_Material']['guid']] == weathering / 'ArchiveWearDecals.mat.meta'
    assert 0 < projector['m_Size']['z'] <= .24 and 0 < projector['m_FadeFactor'] <= 1
    assert all(0 <= projector['m_UVBias'][axis] < projector['m_UVBias'][axis] + projector['m_UVScale'][axis] <= 1
               for axis in ('x', 'y'))
decal_atlas = yaml.safe_load((weathering / 'ArchiveWearDecals.png.meta').read_text())['TextureImporter']
assert decal_atlas['alphaUsage'] == 1

for archive_scene in (archive, experiment):
    source = archive_scene[840000060]['PrefabInstance']['m_SourcePrefab']
    assert guids[source['guid']] == wear_prefab.with_suffix('.prefab.meta')
    filters = [item['MeshFilter']['m_Mesh'] for item in (*archive_scene.values(), *wear_objects.values())
               if 'MeshFilter' in item]
    for model_meta, model_meshes in wear_meshes.items():
        assert {mesh['fileID'] for mesh in filters if guids.get(mesh.get('guid')) == model_meta} == model_meshes
    navigation = archive_scene[1971981892]['MonoBehaviour']
    obstacles = {ref['fileID'] for ref in navigation['nonWalkableGeometry']}
    swing_leaves = {ref['fileID'] for ref in navigation['movingObstacles']}
    assert {840000004, 840000014} | set(range(841000114, 841000205, 10)) <= obstacles
    assert 841000104 not in obstacles
    for wall in (800000393, 800000398, 800000828, 800000658, 800000663, 800000868):
        assert archive_scene[wall + 3]['MeshRenderer']['m_Enabled']
        assert archive_scene[wall + 4]['BoxCollider']['m_Enabled']
    player_diameter = archive_scene[1277915011]['CharacterController']['m_Radius'] * 2
    crouching_height = archive_scene[1277915019]['MonoBehaviour']['crouchingHeight']
    for locker in (65000000, 72000000, 842000000):
        trigger = archive_scene[locker + 2]['BoxCollider']
        zone = archive_scene[locker + 3]['MonoBehaviour']
        assert trigger['m_Enabled'] and trigger['m_IsTrigger']
        assert zone['requiresCrouch']
        assert player_diameter < trigger['m_Size']['x'] < player_diameter + .10
        assert crouching_height < trigger['m_Size']['y'] < 1.86
        assert zone['door'] == {'fileID': locker + 102} and zone['approachPoint'] == {'fileID': locker + 51}
        door = archive_scene[locker + 102]['MonoBehaviour']
        assert door['displayName'] == 'шкаф' and door['openAngle'] < -90
        assert archive_scene[locker + 111]['Transform']['m_Father'] == {'fileID': locker + 101}
        assert {locker + i for i in (14, 24, 34, 44)} <= obstacles and locker + 114 in swing_leaves
    interaction, = [item['MonoBehaviour'] for item in archive_scene.values() if 'MonoBehaviour' in item
                    and item['MonoBehaviour'].get('m_EditorClassIdentifier') == 'Assembly-CSharp::PlayerInteraction']
    prompt = archive_scene[interaction['interactionLabel']['fileID']]['MonoBehaviour']
    assert prompt['m_Script']['guid'] == '5f7201a12d95ffc409449d95f23cf332'
    assert guids[prompt['m_FontData']['m_Font']['guid']] == assets / 'TextMesh Pro/Fonts/LiberationSans.ttf.meta'
    assert prompt['m_FontData']['m_BestFit'] and not prompt['m_RaycastTarget']
    switched_dust = {ref['fileID'] for light in archive_scene[66000102]['MonoBehaviour']['roomLights']
                     for ref in archive_scene[light['fileID']]['MonoBehaviour']['fixtureGlows']
                     if ref['fileID'] in dust_renderers}
    assert switched_dust == dust_renderers - {842001003, 842002003}
    for beam in beam_renderers:
        renderer = archive_scene[beam]['MeshRenderer']
        assert renderer['m_Enabled'] == (beam == 842001003) and not renderer['m_CastShadows']
        assert guids[renderer['m_Materials'][0]['guid']] == weathering / 'ArchiveDustBeam.mat.meta'
        emitter, = archive_scene[beam - 2]['Transform']['m_Children']
        motes = archive_scene[emitter['fileID'] + 2]['MeshRenderer']
        assert motes['m_Enabled'] == renderer['m_Enabled'] and not motes['m_CastShadows']
        assert guids[motes['m_Materials'][0]['guid']] == weathering / 'ArchiveDustMotes.mat.meta'
    assert archive_scene[800000576]['MeshRenderer']['m_Enabled']
    assert archive_scene[800000577]['BoxCollider']['m_Enabled'], 'The fixed glass must block a walk through the wall.'
    window_wall = archive_scene[800000575]['MeshFilter']['m_Mesh']
    assert guids[window_wall['guid']] == weathering / 'ArchiveEntranceWindowWall.fbx.meta'
    assert window_wall['fileID'] == (4300000 if archive_scene is experiment else 4300002)
    if archive_scene is experiment:
        assert all(not archive_scene[fid]['MeshRenderer']['m_Enabled'] for fid in (814000623, 814000633))
    window_glass = archive_scene[843000013]['MeshRenderer']['m_Materials'][0]
    assert guids[window_glass['guid']] == assets / 'ArchivePresentation/CompanyCar/Windshield.mat.meta'
    assert not archive_scene[843000013]['MeshRenderer']['m_Enabled']
    assert 803000190 not in archive_scene
    fence = archive_scene[800001695]['Transform']
    window_frame = archive_scene[843000001]['Transform']
    assert fence['m_LocalPosition']['x'] - fence['m_LocalScale']['x'] * .5 > (
        window_frame['m_LocalPosition']['x'] + window_frame['m_LocalScale']['x'] * .531 + .4)
    assert archive_scene[800001631]['BoxCollider']['m_Size'] == {'x': 3.63, 'y': 2.69, 'z': 4.06}
    assert not archive_scene[800000161]['MeshRenderer']['m_Enabled']
    assert archive_scene[800000162]['BoxCollider']['m_Enabled']

for renderer_name in ('PC_Renderer', 'Mobile_Renderer'):
    renderer = scene_objects(assets / f'Settings/{renderer_name}.asset')
    settings = renderer[11400000]['MonoBehaviour']
    feature_refs = [ref['fileID'] for ref in settings['m_RendererFeatures']]
    [feature] = [renderer[fid]['MonoBehaviour'] for fid in feature_refs
                 if renderer[fid]['MonoBehaviour']['m_Script']['guid'] == 'a1614fc811f8f184697d9bee70ab9fe5']
    assert feature['m_Active'] and feature['m_Settings']['technique'] == 2
    assert struct.pack('<' + 'q' * len(feature_refs), *feature_refs).hex() == settings['m_RendererFeatureMap']
for pipeline_name in ('PC_RPAsset', 'Mobile_RPAsset'):
    assert asset_data(assets / f'Settings/{pipeline_name}.asset')['m_RequireDepthTexture']
print('Archive partitions, windows, dust volumes, steel hiding lockers and URP decals passed.')

joinery = assets / 'ArchivePresentation/Joinery'
joinery_meta = joinery / 'ArchiveJoinery.fbx.meta'
joinery_import = yaml.safe_load(joinery_meta.read_text())['ModelImporter']
joinery_meshes = {row['first'][43]: row['second'] for row in joinery_import['internalIDToNameTable']}
joinery_fbx = joinery_meta.with_suffix('').read_bytes()
assert all(name.encode() + b'\0\1Geometry' in joinery_fbx for name in joinery_meshes.values())
joinery_filters = [obj['MeshFilter']['m_Mesh'] for obj in archive.values() if 'MeshFilter' in obj
                   and guids.get(obj['MeshFilter']['m_Mesh'].get('guid')) == joinery_meta]
assert {mesh['fileID'] for mesh in joinery_filters} <= joinery_meshes.keys()
assert all('_Trim' not in name and '_Corners' not in name for name in joinery_meshes.values())
detail_meta = assets / 'ArchivePresentation/Details/ArchiveDetails.fbx.meta'
detail_names = {row['first'][43]: row['second'] for row in
                yaml.safe_load(detail_meta.read_text())['ModelImporter']['internalIDToNameTable']}
detail_fbx = detail_meta.with_suffix('').read_bytes()
detail_filters = [row['MeshFilter'] for row in archive.values()
                  if 'MeshFilter' in row and guids.get(row['MeshFilter']['m_Mesh'].get('guid')) == detail_meta]
assert {mesh['m_Mesh']['fileID'] for mesh in detail_filters} == detail_names.keys()
assert all(name.encode() + b'\0\1Geometry' in detail_fbx for name in detail_names.values())
casings = [mesh for mesh in detail_filters if detail_names[mesh['m_Mesh']['fileID']] in {'Jamb', 'RoundedJamb'}]
assert len(casings) == len(clear_span) + 1
rounded_names = {archive[mesh['m_GameObject']['fileID']]['GameObject']['m_Name'] for mesh in casings
                 if detail_names[mesh['m_Mesh']['fileID']] == 'RoundedJamb'}
assert len(rounded_names) == 6 and 'Supply closet casing' in rounded_names
lintels = {row['GameObject']['m_Name'].removesuffix(': lintel'): row['GameObject']
           for row in archive.values() if 'GameObject' in row and row['GameObject']['m_Name'].endswith(': lintel')}
for mesh in casings:
    owner = archive[mesh['m_GameObject']['fileID']]['GameObject']
    anchor = lintels[owner['m_Name'].removesuffix(' casing')]
    opening = archive[owner['m_Component'][0]['component']['fileID']]['Transform']
    header = archive[anchor['m_Component'][0]['component']['fileID']]['Transform']
    position = opening['m_LocalPosition']
    span = header['m_LocalScale']
    assert position['x'] == header['m_LocalPosition']['x'] and position['z'] == header['m_LocalPosition']['z']
    assert abs(opening['m_LocalScale']['x'] * 2 - max(span['x'], span['z'])) < 0.0001
    assert abs(position['y'] + opening['m_LocalScale']['y'] * 2.4 - (header['m_LocalPosition']['y'] - span['y'] / 2)) < 0.0001
assert sum(detail_names[m['m_Mesh']['fileID']] == 'WallSwitchPlate' for m in detail_filters) == len(archive_component(66000102)['roomLights'])
moving_obstacles = {ref['fileID'] for ref in nav['movingObstacles']}
hinged_passages = [obj['MonoBehaviour'] for obj in archive.values() if 'MonoBehaviour' in obj
                   and obj['MonoBehaviour'].get('m_EditorClassIdentifier') == 'Assembly-CSharp::Door'
                   and obj['MonoBehaviour']['m_GameObject']['fileID'] not in {65000100, 72000100, 842000100}]
assert len(hinged_passages) == 13
assert {door['m_GameObject']['fileID'] for door in hinged_passages if 'pairedLeafPivot' in door} == {66000000, 800001250, 800001265}
for door in hinged_passages:
    leaves = []
    for pivot_field in ('leafPivot', 'pairedLeafPivot') if 'pairedLeafPivot' in door else ('leafPivot',):
        pivot = archive[door[pivot_field]['fileID']]['Transform']
        assert archive[pivot['m_Father']['fileID']]['Transform']['m_GameObject'] == door['m_GameObject']
        leaf_ref, = pivot['m_Children']
        leaf = archive[leaf_ref['fileID']]['Transform']
        components = archive[leaf['m_GameObject']['fileID']]['GameObject']['m_Component']
        mesh, = (archive[ref['component']['fileID']]['MeshFilter']['m_Mesh'] for ref in components
                 if 'MeshFilter' in archive[ref['component']['fileID']])
        assert guids[mesh['guid']] in {joinery_meta, assets / 'ArchivePresentation/ArchiveSetDressing/ArchiveMotelDoor.fbx.meta'}
        collider, = (ref['component']['fileID'] for ref in components if 'BoxCollider' in archive[ref['component']['fileID']])
        assert archive[collider]['BoxCollider']['m_Enabled'] == 1
        assert (collider in moving_obstacles) == (door['m_GameObject']['fileID'] != 66000000)
        leaves.append(leaf)
    if len(leaves) == 2:
        assert leaves[0]['m_LocalScale'] == leaves[1]['m_LocalScale']
        assert leaves[0]['m_LocalPosition']['x'] == -leaves[1]['m_LocalPosition']['x']
    else:
        assert leaves[0]['m_LocalScale']['x'] > 1.7
assert archive_component(66000002)['lockedBarrier']['fileID'] == 66000022
assert archive_component(66000102)['entrance']['fileID'] == 66000002
assert not archive[66000022]['BoxCollider']['m_Enabled'] and not archive[66000022]['BoxCollider']['m_IsTrigger']
print('Archive casings, switch models, single and double door leaves and the hunt seal passed.')

panel = archive_component(archive_component(68000005)['panel']['fileID'])
breakers = [archive_component(ref['fileID']) for ref in panel['breakers']]
assert len(breakers) == 9 and sum(b['initiallyOn'] == 0 for b in breakers) == 3
for breaker in breakers:
    assert breaker['panel'] == archive_component(68000005)['panel']
    controls = archive[breaker['m_GameObject']['fileID']]['GameObject']['m_Component']
    hitbox, = (archive[ref['component']['fileID']]['BoxCollider'] for ref in controls
               if 'BoxCollider' in archive[ref['component']['fileID']])
    assert not hitbox['m_Enabled'] and not hitbox['m_IsTrigger']
    assert 'MeshRenderer' in archive[breaker['statusLight']['fileID']]
book = archive_component(archive_component(1944482477)['presentation']['fileID'])
assert 'MeshFilter' in archive[book['ink']['fileID']]
assert 'Transform' in archive[book['pen']['fileID']]
print('Breaker controls and writing-book visual links passed.')

furnishings = assets / 'ArchivePresentation/Furnishings'
set_dressing = assets / 'ArchivePresentation/ArchiveSetDressing'
furnished_models = {furnishings: set(), set_dressing: set()}
for obj in archive.values():
    if 'MeshFilter' not in obj:
        continue
    mesh = obj['MeshFilter']['m_Mesh']
    model = guids.get(mesh.get('guid'))
    if model is None or model.parent not in furnished_models:
        continue
    assert model.name.endswith('.fbx.meta') and mesh['fileID'] == 4300000
    owner = archive[obj['MeshFilter']['m_GameObject']['fileID']]['GameObject']
    renderer, = (archive[ref['component']['fileID']]['MeshRenderer'] for ref in owner['m_Component']
                 if 'MeshRenderer' in archive[ref['component']['fileID']])
    material_ref, = renderer['m_Materials']
    assert guids[material_ref['guid']].parent == model.parent
    furnished_models[model.parent].add(model)
superseded = {
    furnishings: {'PowerCabinet.fbx.meta'},
    set_dressing: {'ArchiveCastRadiator.fbx.meta', 'ArchiveLoveseat.fbx.meta'},
}
for folder, models in furnished_models.items():
    assert models == {path for path in folder.glob('*.fbx.meta') if path.name not in superseded[folder]}
assert len(furnished_models[furnishings]) == 24
assert len(furnished_models[set_dressing]) == 16
for objects in (main, archive, hub):
    movement = objects[1277915013]['MonoBehaviour']
    assert 1.5 <= movement['moveSpeed'] <= 1.9
    assert movement['crouchSpeed'] < movement['moveSpeed'] < movement['sprintSpeed']
print('Archive furnishing scene links and player movement speeds passed.')


board = archive_component(75500505)
assert board['m_GameObject'] == {'fileID': 75500500}
assert board['mission'] == {'fileID': 50010005} and board['breaker'] == {'fileID': 68000001}
board_material, = archive[75500503]['MeshRenderer']['m_Materials']
assert board_material['fileID'] == 2100000
assert guids[board_material['guid']] == assets / 'ArchivePresentation/ArchiveWallPlan.mat.meta'

assert archive[75500504]['BoxCollider']['m_Enabled'] and not archive[75500504]['BoxCollider']['m_IsTrigger']
for name, count, zone in [('Easy', 3, 1), ('Normal', 2, 0), ('Hard', 1, 3)]:
    difficulty_settings = asset_data(assets / f'Settings/Difficulty{name}.asset')
    assert difficulty_settings['equipmentMapHints'] == count and difficulty_settings['preferredReserveZone'] == zone
assert not experiment[75500505]['MonoBehaviour']['hints']
assert [hint['reserveIndex'] for hint in board['hints']] == [3, 4, 0]
assert [hint['floor'] for hint in board['hints']] == [1, 0, 1]
assert [floor['title'] for floor in board['floors']] == ['Подвал', 'Первый этаж']
for hint in board['hints']:
    position = archive_setup['reservePositions'][hint['reserveIndex']]
    collider = archive[hint['room']['fileID']]['BoxCollider']
    owner = archive[collider['m_GameObject']['fileID']]['GameObject']
    transform = archive[owner['m_Component'][0]['component']['fileID']]['Transform']
    for axis in ('x', 'y', 'z'):
        center = transform['m_LocalPosition'][axis] + collider['m_Center'][axis]
        assert abs(position[axis] - center) < collider['m_Size'][axis] / 2

breath = archive_component(75500510)
assert breath['m_GameObject'] == {'fileID': 1277915010} and breath['coldThreshold'] == 7
textures = [(floor['plan'], (864, 576)) for floor in board['floors']]
textures += [(board['icons'], (576, 64)), (breath['vapor'], (128, 92))]
for reference, dimensions in textures:
    assert reference['fileID'] == 2800000
    texture = Path(str(guids[reference['guid']])[:-5]).read_bytes()
    assert texture[:8] == b'\x89PNG\r\n\x1a\n' and struct.unpack('>II', texture[16:24]) == dimensions
assert archive[75200202]['Light']['m_Shadows']['m_Type'] == 2
assert archive[75200202]['Light']['m_Type'] == 0
assert archive_component(75200201)['m_AdditionalLightsShadowResolutionTier'] == 0
print('Workroom map floors, reserve locations, difficulty limits, PNG assets, breath and basement spotlight passed.')

print('Archive door widths, dual stair graph, safe workroom, pickup point and camera links passed.')


areas = yaml.safe_load((root / 'ProjectSettings/NavMeshAreas.asset').read_text().split('\n', 3)[3])['NavMeshProjectSettings']['areas']
assert areas[3]['name'] == 'Salt' and areas[4]['name'] == 'Hiding'
input_data = json.loads((assets / 'Input/PlayerControls.inputactions').read_text())
player_map = next(item for item in input_data['maps'] if item['name'] == 'Player')
for name, path in [('Drop', '<Keyboard>/g'), ('Interact', '<Keyboard>/e'), ('Use', '<Mouse>/rightButton'), ('Flashlight', '<Keyboard>/f'), ('Slot1', '<Keyboard>/1'), ('Slot2', '<Keyboard>/2'), ('Slot3', '<Keyboard>/3')]:
    assert any(binding['action'] == name and binding['path'] == path for binding in player_map['bindings']), (name, path)
for path in (assets / 'Editor').glob('*.cs'):
    for reference in re.findall(r'LoadAssetAtPath<\w+>\("([^"]+)"\)', path.read_text()):
        assert (root / reference).exists(), f'Missing validation asset: {reference}'
assert not (assets / 'Editor/SoundHidingValidation.cs').exists(), 'Removed fixture must stay removed.'
audio_profile = yaml.safe_load((assets / 'Settings/PrototypeAudio.asset').read_text().split('\n', 3)[3])['MonoBehaviour']
library_bindings = {
    'ghostLoop': 'HuntWail', 'doorOpen': 'WoodenDoorCreak', 'doorClose': 'DoorLatchImpact', 'itemThrow': 'ItemThrowSweep',
    'impact': 'ItemContact', 'heavyImpact': 'ItemHeavyContact', 'cabinetClose': 'CabinetLatch',
    'flashlightToggle': 'FlashlightToggle', 'mechanicalSwitch': 'MechanicalSwitch',
    'writingScratch': 'WritingScratch', 'mapPageClick': 'MapPageClick',
    'inventoryClick': 'InventoryClick', 'cameraTune': 'CameraTune',
    'monitorShutdown': 'MonitorShutdown', 'monitorFan': 'MonitorFan', 'carPass': 'CompanyCarPass',
    'extractionConfirm': 'ExtractionConfirm', 'ghostAttack': 'GhostAttackGrowl',
}
loops = {'ghostLoop', 'monitorFan'}
sound_library = assets / 'Audio/ArchiveSoundLibrary'


def check_short_clip(clip, loop=False, fade_out=False):
    with wave.open(str(clip), 'rb') as stream:
        assert (stream.getnchannels(), stream.getsampwidth(), stream.getframerate()) == (1, 2, 24000)
        pcm = stream.readframes(stream.getnframes())
    samples = struct.unpack('<' + 'h' * (len(pcm) // 2), pcm)
    assert 0 < max(abs(value) for value in samples) < 32767, f'Empty/clipped clip: {clip}'
    if loop:
        assert abs(samples[0] - samples[-1]) < 1311, f'Loop seam jump: {clip}'
    else:
        assert samples[0] == 0 and (not fade_out or samples[-1] == 0), f'One-shot fade missing: {clip}'
    return len(samples) / 24000


for field in ['playerStep', 'ghostStep', 'huntStart', 'huntEnd', *library_bindings]:
    reference = audio_profile[field]
    assert reference['fileID'] == 8300000 and reference['guid'] in guids, f'Missing clip: {field}'
    clip = Path(str(guids[reference['guid']])[:-5])
    if field in library_bindings:
        assert clip == sound_library / f'{library_bindings[field]}.wav'
    check_short_clip(clip, loop=field in loops, fade_out=field in library_bindings)

steps = audio_profile['playerStepVariations']
assert len(steps) == 4
for index, reference in enumerate(steps, 1):
    clip = sound_library / f'ConcreteFootstep{index}.wav'
    assert reference['fileID'] == 8300000 and guids[reference['guid']] == clip.with_suffix('.wav.meta')
    assert 0.18 < check_short_clip(clip, fade_out=True) < 0.30
assert len(list(sound_library.glob('*.wav'))) == len(library_bindings) + len(steps)
assert sum(path.stat().st_size for path in sound_library.glob('*.wav')) < 2 * 1024 * 1024
assert sum(path.stat().st_size for path in (assets / 'Audio').glob('*.wav') if path.name != 'ArchiveDispatchReply.wav') < 640 * 1024

ambience = archive_component(66000203)
assert ambience['m_GameObject'] == archive_component(66000202)['m_GameObject']
assert guids[ambience['m_Script']['guid']] == assets / 'Scripts/Audio/ArchiveAmbience.cs.meta'
assert ambience['player'] == {'fileID': 1277915012} and ambience['session'] == route['session']
volume_ids = [ref['fileID'] for ref in ambience['indoorVolumes']]
assert {1314804768, 50001002, 1723003170, 71000102, 50030062}.issubset(volume_ids)
assert all(archive_transform(fid)['m_LocalPosition']['y'] == 0 for fid in volume_ids)
basement_audio = ambience['basementVolume']['fileID']
assert archive_transform(basement_audio)['m_LocalPosition']['y'] == -3.1
assert archive[basement_audio]['BoxCollider']['m_Size']['x'] == 31.2
for fid in (*volume_ids, ambience['basementVolume']['fileID']):
    collider = archive[fid]['BoxCollider']
    assert collider['m_Enabled'] and collider['m_IsTrigger']

ambience_dir = assets / 'Audio/ArchiveAmbience'
for field, name, channels in [
    ('archiveOutdoorAmbience', 'Wind', 2), ('archiveIndoorAmbience', 'HouseRoomTone', 2),
    ('archiveBasementAmbience', 'Underground', 1),
]:
    path = ambience_dir / f'{name}.wav'
    reference = audio_profile[field]
    assert reference['fileID'] == 8300000 and guids[reference['guid']] == path.with_suffix('.wav.meta')
    with wave.open(str(path), 'rb') as stream:
        assert (stream.getnchannels(), stream.getsampwidth(), stream.getframerate()) == (channels, 2, 24000)
        assert 10 * 24000 <= stream.getnframes() <= 45 * 24000
        samples = array('h', stream.readframes(stream.getnframes()))
    assert 0 < max(map(abs, samples)) < 32767
    assert all(abs(samples[i] - samples[i - channels]) < 512 for i in range(channels)), f'Loop seam: {path}'

sequence = yaml.safe_load((assets / 'Settings/HuntSequence.asset').read_text().split('\n', 3)[3])['MonoBehaviour']
assert sequence['warningDuration'] >= 0 and sequence['flickerInterval'] >= 0.1
print('Shared audio, 18 library cues, four player steps and three Archive ambience zones passed audio checks.')
print(f'{len(sources)} C# files parsed; {len(guids)} unique GUIDs; input, area IDs and validation asset paths passed.')
print('Static checks only. Unity compilation, Editor validations, physics, NavMesh and gameplay are NOT run by this script.')
