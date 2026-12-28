extends SceneTree
## Dresses every figure in the game in the same set of movements: man, woman and the four alien kinds of this family.
## Source: the CC0 movement clips of Mesh2Motion (docs/ASSET_LICENSES.md), packed by tools/blender/read_clips.py + pack_clips.py.
## Result: assets/moves/<figure>.res, one AnimationLibrary each. An Animation carries what the game needs to know about it:
##   loop_mode, and meta "speed": the m/s at which its feet do not slide (0 = it stays where it is).
## All our skeletons have the same bone names. A clip says how far each bone has turned from the T-pose; our figures rest with their arms
## and legs a little spread, so arms and legs are first brought into that T-pose, then turned the same way.
## Run: HD_MOVES=<folder>/mesh2motion_packed <godot> --headless --path . -s tools/art/make_moves.gd [-- name name ...]

const RIGS := {"man": "people/man", "woman": "people/woman", "grey": "aliens/grey", "tall": "aliens/tall", "reptilian": "aliens/reptilian", "mantis": "aliens/mantis"}
const PEOPLE := ["man", "woman"]
var FPS := 24.0   # (runners 48: their feet are on the ground for a tenth of a second)
## ours -> theirs
const BONES := {"hips": "pelvis", "spine": "spine_01", "spine_02": "spine_02", "chest": "spine_03", "neck": "neck_01", "head": "head",
	"clavicle_l": "clavicle_l", "upperarmL": "upperarm_l", "forearmL": "lowerarm_l", "handL": "hand_l",
	"clavicle_r": "clavicle_r", "upperarmR": "upperarm_r", "forearmR": "lowerarm_r", "handR": "hand_r",
	"thighL": "thigh_l", "shinL": "calf_l", "footL": "foot_l", "thighR": "thigh_r", "shinR": "calf_r", "footR": "foot_r"}
## which bones are first brought into the T-pose, by the joint at their other end; hands go along with the forearm
const LIMBS := {"upperarmL": "forearmL", "forearmL": "handL", "upperarmR": "forearmR", "forearmR": "handR", "thighL": "shinL", "shinL": "footL", "thighR": "shinR", "shinR": "footR"}

## name: [clip, how it stands, more]. How it stands:
##   step  one foot is always on the ground (walking)       clip  its lowest moment touches the ground (running, jumping)
##   lie   whatever is lowest always touches the ground      free  as it is (in the air, hanging)
##   seat  what it sits on is as high as in the old "sit" pose, so each can take the other's place
## more: once (does not go round), who ("people" / "aliens" / a list; without it: everyone), man / woman (another clip for them),
##   until (the clip is only good up to this frame), pace (m/s the feet are made to go, for a man's legs), stride / stride_alien (the legs reach that much further), top (chest, arms and head as in this pose, whatever the legs do)
##   gait: whose legs go as people's legs really do (WALKING, RUNNING; the clip gives arms, back and head): "time" seconds for one round of a
##   man (longer legs take longer), "wide" how far they reach (1 = as in the tables), "crouch" degrees the knees stay bent, "back" backwards,
##   "run" m/s a man runs (in place of time and wide, see RUNS), "lean" and "head" degrees back and head lean forward on the whole, "arms" [where
##   the arms swing: degrees ahead, how far to either side of that, how far the elbows are bent], "apart" degrees the legs are spread, "limp" the
##   right leg hurts
## RULE : the foot that carries the body stands still on the ground.
## _plant() bends every walk and run until that is exactly so, and says how fast it goes.
## RULE : no walk without "gait". The clips step
## like puppets (thigh 63-79 degrees up, the knee 13-26 cm higher than standing; people: 25 degrees, 5 cm), and stretching them made it worse.
const MOVES := {
	# on their way
	"walk": ["walk", "step", {"woman": "walk-female", "gait": {"time": 1.08, "head": 2.0, "arms": [-1.0, 19.0, 22.0]}}],
	"walk_happy": ["walk-happy", "step", {"gait": {"time": 1.0, "wide": 1.05, "lean": 0.0, "head": -2.0, "arms": [0.0, 24.0, 28.0]}}],
	"walk_carry": ["walk-carry", "step", {"gait": {"time": 1.2, "wide": 0.72, "crouch": 6.0, "lean": -3.0, "head": 3.0}}],
	"walk_old": ["walk-cautious", "step", {"gait": {"time": 1.35, "wide": 0.6, "crouch": 16.0, "lean": 15.0, "head": 4.0}}],
	"walk_dizzy": ["drunk-walk", "step", {"gait": {"time": 1.4, "wide": 0.7, "crouch": 9.0, "apart": 4.0, "lean": 6.0}}],
	"walk_hurt": ["walk-injured", "step", {"gait": {"time": 1.5, "wide": 0.6, "crouch": 4.0, "limp": true}}],
	"jog": ["jog", "run", {"gait": {"run": 4.2, "lean": 8.0, "head": 3.0, "calm": 0.26, "jog_arms": [-13.0, 29.0, 86.0, 13.0, 16.0]}}],
	"run": ["sprint", "run", {"gait": {"run": 7.0, "lean": 15.0, "head": 4.0}}],
	"plough": ["push", "step"],
	# standing about
	"idle": ["idle-subtle", "step"],
	"stand_a": ["idle-a", "step"],
	"arms_folded": ["idle-foldarms", "step"],
	"listen": ["idle-listening", "step"],
	"talk": ["idle-talking", "step"],
	"greet": ["greeting", "step", {"once": true}],
	"nod": ["head-nod", "step", {"once": true}],
	"no": ["reject", "step", {"once": true}],
	"confused": ["confused", "step"],
	"clap": ["clapping", "step"],
	"cheer": ["cheer-two-arms", "clip"],
	"cheer_one": ["cheer-one-arms", "clip"],
	"victory": ["victory", "clip"],
	"sing": ["singing", "step"],
	"bow": ["bow", "step", {"once": true}],
	"pray": ["pray", "lie"],
	"interact": ["interact", "step"],
	"pick_up": ["pick-up", "step", {"once": true}],
	"sit_ground": ["sit-ground-idle", "lie"],
	"sleep": ["sleeping", "lie"],
	# at work
	"hammer": ["hammering", "step"],
	"fix_low": ["fixing-kneeling", "lie"],
	"dig": ["shovel-dig", "step"],
	"harvest": ["farm-harvest", "step"],
	"plant": ["farm-plantseed", "step"],
	"water": ["farm-watering", "step"],
	"chop": ["chop-wood", "step"],
	"fish": ["fishing-reel", "step"],
	"bucket": ["@bucket", "step"],
	# afraid, surprised, hurt
	"wonder": ["@wonder", "step"],
	"swat": ["@swat", "step"],
	"cower": ["crouch-idle", "step", {"arms": "head"}],
	"cry": ["sit-ground-crying", "lie"],
	"help": ["help-two-arms", "step"],
	"tired": ["tired-hunched", "step"],
	"dizzy": ["dizzy", "step"],
	"angry": ["angry", "step"],
	"insult": ["insult", "step"],
	"flail": ["freefall", "free"],
	"tumble": ["tumbling", "free"],
	"roll": ["roll", "lie", {"once": true}],
	"hit": ["hit-chest", "step", {"once": true}],
	"knocked": ["hit-knockback", "lie", {"once": true, "until": 14}],
	"fall_back": ["death-c", "lie", {"once": true}],
	"fall_side": ["death-d", "lie", {"once": true}],
	"fall_front": ["death-a", "lie", {"once": true}],
	"get_up": ["laytoidle", "lie", {"once": true}],
	"punch": ["punch-cross", "step"],
	"hook": ["melee-hook", "step", {"once": true}],
	# having fun
	"jacks": ["jumping-jacks", "clip"],
	"backflip": ["backflip", "clip", {"once": true}],
	"dance_pump": ["dance-arm-pump", "step"],
	"dance_charleston": ["dance-charleston", "step"],
	"dance_hip": ["dance-reach-hip", "step"],
	"dance_simple": ["dance-simple", "step"],
}

var _raw := PackedFloat32Array()
var _head: Dictionary
var _rows := 0            # floats per frame
var _src_rest := {}       # their bone -> where its joint is in the T-pose
var _says := ""


func _init() -> void:
	var dir := OS.get_environment("GOA_CLIPS")
	_head = JSON.parse_string(FileAccess.get_file_as_string(dir + "/clips.json"))
	_raw = FileAccess.get_file_as_bytes(dir + "/clips.bin").to_float32_array()
	_rows = _head["bones"].size() * 4 + 3
	for b: String in _head["rest"]:
		var p: Array = _head["rest"][b]
		_src_rest[b] = Vector3(p[0], p[1], p[2])
	for rig: String in ["man", "woman"]:
		var t0 := Time.get_ticks_msec()
		var body := _body(rig)
		_says = ""
		var clips := {}
		for nm: String in MOVES:
			var more: Dictionary = (MOVES[nm][2] if MOVES[nm].size() > 2 else {}).duplicate()
			clips[nm] = _move(body, nm, more.get(rig, MOVES[nm][0]), MOVES[nm][1], more)
		_sheet(rig, body, clips)
		print("BAKED %s: %d movements, %d ms" % [rig, clips.size(), Time.get_ticks_msec() - t0])
		print("      ", _says)
	quit()


## Every pose of every movement as bone matrices (pose x bind), 12 floats a bone (rows of 3 x 4), and a list of what is where.
func _sheet(rig: String, body: Dictionary, clips: Dictionary) -> void:
	var skin: Skin = body["skin"]
	var up: Transform3D = body["up"]
	var names: Array[String] = []
	for b in skin.get_bind_count():
		names.append(String(skin.get_bind_name(b)) if String(skin.get_bind_name(b)) != "" else String(body["names"][skin.get_bind_bone(b)]))
	var data := PackedFloat32Array()
	var list := {}
	var row := 0
	for nm: String in clips:
		var a: Animation = clips[nm]
		var fps := 24.0 if a.length < 1.0 else (18.0 if a.length < 2.2 else 11.0)
		var n := maxi(2, ceili(a.length * fps))
		list[nm] = {"row": row, "count": n, "fps": n / a.length, "loop": a.loop_mode != Animation.LOOP_NONE, "speed": float(a.get_meta("speed", 0.0))}
		var track := {}
		for t in a.get_track_count():
			track[[String(a.track_get_path(t)).get_slice(":", 1), a.track_get_type(t)]] = t
		for f in n + 1:
			var at := minf(a.length * f / float(n), a.length)
			if f == n and a.loop_mode != Animation.LOOP_NONE:
				at = 0.0
			var g := {}
			for b: String in body["order"]:
				var l: Transform3D = body["local"][b]
				if track.has([b, Animation.TYPE_ROTATION_3D]):
					l.basis = Basis(a.rotation_track_interpolate(track[[b, Animation.TYPE_ROTATION_3D]], at))
				if track.has([b, Animation.TYPE_POSITION_3D]):
					l.origin = a.position_track_interpolate(track[[b, Animation.TYPE_POSITION_3D]], at)
				g[b] = (g[body["parent"][b]] as Transform3D) * l if body["parent"][b] != "" else l
			for b in names.size():
				var x: Transform3D = up * (g[names[b]] as Transform3D) * skin.get_bind_pose(b)
				for k in 3:
					data.append_array([x.basis.x[k], x.basis.y[k], x.basis.z[k], x.origin[k]])
			row += 1
	var rest := {}
	for b in names.size():
		var r := skin.get_bind_pose(b).affine_inverse()
		rest[names[b]] = [r.origin.x, r.origin.y, r.origin.z]
	var f := FileAccess.open("res://out/%s_poses.bin" % rig, FileAccess.WRITE)
	f.store_buffer(data.to_byte_array())
	f.close()
	f = FileAccess.open("res://out/%s_poses.json" % rig, FileAccess.WRITE)
	f.store_string(JSON.stringify({"bones": names, "rows": row, "clips": list, "rest": rest}))
	f.close()


func _own_wonder() -> Array:
	var legs := {"leg_l": Vector3(0.07, -1, 0.02), "leg_r": Vector3(-0.07, -1, -0.04)}
	var a := {"back": [-7, 0, 0], "head": [-24, 6, 0], "arm_l": Vector3(0.38, -0.85, 0.35), "fore_l": Vector3(0.12, 0.2, 0.95), "arm_r": Vector3(-0.38, -0.85, 0.35), "fore_r": Vector3(-0.12, 0.2, 0.95)}
	var b := {"back": [-4, 10, 0], "head": [-28, -8, 0], "arm_l": Vector3(0.45, -0.85, 0.15), "fore_l": Vector3(-0.35, 0.3, 0.85), "arm_r": Vector3(-0.3, 0.15, 0.95), "fore_r": Vector3(-0.05, 0.65, 0.75)}
	var c := {"back": [-9, -6, 0], "head": [-30, 4, 6], "arm_l": Vector3(0.5, -0.82, 0.25), "fore_l": Vector3(-0.72, 0.42, 0.5), "arm_r": Vector3(-0.5, -0.82, 0.25), "fore_r": Vector3(0.72, 0.42, 0.5)}
	for p: Dictionary in [a, b, c]:
		p.merge(legs)
	return _sequence([a, b, a, c], 0.7, 0.7)


## Bees: ducking and beating the air on both sides.
func _own_swat() -> Array:
	var a := {"hips": [12, 0, 0], "back": [16, 24, 6], "head": [10, -14, 0], "arm_l": Vector3(0.75, 0.55, 0.35), "fore_l": Vector3(-0.35, 0.9, 0.25), "arm_r": Vector3(-0.85, -0.15, 0.45), "fore_r": Vector3(0.1, 0.55, 0.8),
		"leg_l": Vector3(0.16, -0.95, 0.28), "shin_l": Vector3(0.05, -0.97, -0.24), "leg_r": Vector3(-0.14, -0.97, 0.18), "shin_r": Vector3(-0.05, -0.97, -0.24)}
	var b := {"hips": [16, 0, 0], "back": [20, -26, -6], "head": [14, 16, 0], "arm_r": Vector3(-0.75, 0.55, 0.35), "fore_r": Vector3(0.35, 0.9, 0.25), "arm_l": Vector3(0.85, -0.15, 0.45), "fore_l": Vector3(-0.1, 0.55, 0.8),
		"leg_l": Vector3(0.14, -0.93, 0.34), "shin_l": Vector3(0.05, -0.95, -0.3), "leg_r": Vector3(-0.16, -0.93, 0.34), "shin_r": Vector3(-0.05, -0.95, -0.3)}
	var c := a.duplicate()
	c.merge({"back": [24, 10, 0], "arm_l": Vector3(0.6, 0.75, 0.3), "fore_l": Vector3(-0.8, 0.5, 0.3), "arm_r": Vector3(-0.6, 0.7, 0.4), "fore_r": Vector3(0.8, 0.45, 0.3)}, true)
	return _sequence([a, b, a, c, b, a, b, c], 0.02, 0.15)


## A bucket of water: back over the right side, then out it goes.
func _own_bucket() -> Array:
	var a := {"hips": [6, -22, 0], "back": [10, -34, 0], "head": [-8, 40, 0], "arm_l": Vector3(-0.2, -0.85, 0.35), "fore_l": Vector3(-0.55, -0.7, -0.1), "arm_r": Vector3(-0.65, -0.7, -0.35), "fore_r": Vector3(-0.35, -0.85, -0.3),
		"leg_l": Vector3(0.12, -0.95, 0.3), "shin_l": Vector3(0.02, -0.98, -0.1), "leg_r": Vector3(-0.16, -0.95, -0.12), "shin_r": Vector3(-0.08, -0.95, -0.3)}
	var b := {"hips": [4, 10, 0], "back": [-6, 16, 0], "head": [-6, -8, 0], "arm_l": Vector3(0.12, 0.05, 1), "fore_l": Vector3(-0.05, 0.3, 0.95), "arm_r": Vector3(-0.12, 0.05, 1), "fore_r": Vector3(0.05, 0.3, 0.95),
		"leg_l": Vector3(0.12, -0.9, 0.42), "shin_l": Vector3(0.02, -0.98, -0.18), "leg_r": Vector3(-0.14, -0.95, -0.25), "shin_r": Vector3(-0.08, -0.92, -0.38)}
	var c := b.duplicate()
	c.merge({"back": [2, 8, 0], "arm_l": Vector3(0.2, -0.75, 0.6), "fore_l": Vector3(-0.1, -0.5, 0.85), "arm_r": Vector3(-0.2, -0.75, 0.6), "fore_r": Vector3(0.1, -0.5, 0.85)}, true)
	return _sequence([a, b, c], 0.08, 0.28)


## What is needed of a figure: its skeleton at rest, how its limbs get into the T-pose, and for every bone the points of the body that stick out most.
func _body(rig: String) -> Dictionary:
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	doc.append_from_file("res://src/%s.glb" % rig, state)
	var n: Node = doc.generate_scene(state)
	var sk := n.find_child("Skeleton3D", true, false) as Skeleton3D
	var out := {"rig": rig, "path": String(n.get_path_to(sk)), "rest": {}, "local": {}, "parent": {}, "into_t": {}, "points": {}, "order": [], "old": {}, "tops": {}}
	for i in sk.get_bone_count():
		var b := sk.get_bone_name(i)
		out["rest"][b] = sk.get_bone_global_rest(i)
		out["local"][b] = sk.get_bone_rest(i)
		out["parent"][b] = sk.get_bone_name(sk.get_bone_parent(i)) if sk.get_bone_parent(i) >= 0 else ""
		out["order"].append(b)
	for b: String in BONES:
		out["into_t"][b] = Quaternion.IDENTITY
	for b: String in LIMBS:
		var mine: Vector3 = (out["rest"][LIMBS[b]].origin - out["rest"][b].origin).normalized()
		var theirs: Vector3 = (_src_rest[BONES[LIMBS[b]]] - _src_rest[BONES[b]]).normalized()
		out["into_t"][b] = Quaternion(mine, theirs)
	out["into_t"]["handL"] = out["into_t"]["forearmL"]
	out["into_t"]["handR"] = out["into_t"]["forearmR"]
	out["leg"] = out["rest"]["hips"].origin.y / _src_rest["pelvis"].y
	# the body's outermost points, each in the frame of the bone that carries it
	var mine_of := {}
	for mi: MeshInstance3D in n.find_children("*", "MeshInstance3D", true, false):
		for s in mi.mesh.get_surface_count():
			var arr := mi.mesh.surface_get_arrays(s)
			var v: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
			var bo: PackedInt32Array = arr[Mesh.ARRAY_BONES]
			var we: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
			var per := bo.size() / v.size()
			for i in v.size():
				var top := 0
				for k in per:
					if we[i * per + k] > we[i * per + top]:
						top = k
				var bind := bo[i * per + top]
				var b := String(mi.skin.get_bind_name(bind))
				if b == "":
					b = sk.get_bone_name(mi.skin.get_bind_bone(bind))
				if rig == "mantis" and b == "chest" and v[i].y < 1.4:   # (the wing case is pressed flat: nobody lies in the air on top of it)
					continue
				if not mine_of.has(b):
					mine_of[b] = PackedVector3Array()
				mine_of[b].append(mi.skin.get_bind_pose(bind) * v[i])
	var ways: Array[Vector3] = []
	for x in [-1, 0, 1]:
		for y in [-1, 0, 1]:
			for z in [-1, 0, 1]:
				if x != 0 or y != 0 or z != 0:
					ways.append(Vector3(x, y, z).normalized())
	for b: String in mine_of:
		var keep := PackedVector3Array()
		for w in ways:
			var best := Vector3.ZERO
			var far := -INF
			for p: Vector3 in mine_of[b]:
				if p.dot(w) > far:
					far = p.dot(w)
					best = p
			if not keep.has(best):
				keep.append(best)
		out["points"][b] = keep
	var least := INF
	for b: String in out["points"]:
		for p: Vector3 in (out["rest"][b] as Transform3D) * (out["points"][b] as PackedVector3Array):
			least = minf(least, p.y)
	var ap := n.find_child("AnimationPlayer", true, false) as AnimationPlayer
	for nm in ap.get_animation_list():
		out["old"][nm] = ap.get_animation(nm).duplicate(true)
	for pose: String in ["aim", "film"]:   # how these poses hold each bone, in the skeleton's frame
		if not out["old"].has(pose):
			continue
		var p: Animation = out["old"][pose]
		var g := {}
		for b: String in out["order"]:
			var t := p.find_track("%s:%s" % [out["path"], b], Animation.TYPE_ROTATION_3D)
			var l: Transform3D = out["local"][b]
			if t >= 0:
				l.basis = Basis(p.rotation_track_interpolate(t, p.length * 0.5))
			g[b] = (g[out["parent"][b]] as Transform3D) * l if out["parent"][b] != "" else l
		out["tops"][pose] = g
	out["seat"] = _under(out)
	var first := n.find_children("*", "MeshInstance3D", true, false)[0] as MeshInstance3D
	out["skin"] = first.skin.duplicate()
	out["names"] = out["order"].duplicate()
	var way := Transform3D.IDENTITY   # from the skeleton to the figure
	var node: Node = sk
	while node != n:
		way = (node as Node3D).transform * way
		node = node.get_parent()
	out["up"] = (n as Node3D).transform * way
	print("MOVES %s: at rest the lowest point is at %.3f m, bones with a body %d" % [rig, least, out["points"].size()])
	n.free()
	return out


## One frame of a clip: their bone -> turn from the T-pose, "at" -> the pelvis.
func _frame(clip: String, f: int) -> Dictionary:
	var o := int(_head[clip]["at"]) + f * _rows
	var out := {}
	for j in (_head["bones"] as Array).size():
		out[_head["bones"][j]] = Quaternion(_raw[o + j * 4], _raw[o + j * 4 + 1], _raw[o + j * 4 + 2], _raw[o + j * 4 + 3]).normalized()
	o += _rows - 3
	out["at"] = Vector3(_raw[o], _raw[o + 1], _raw[o + 2])
	return out


func _move(body: Dictionary, nm: String, clip: String, stand: String, more: Dictionary) -> Animation:
	var frames: Array = []
	if clip.begins_with("@"):
		frames = call("_own_" + clip.substr(1))
	else:
		var count := mini(int(_head[clip]["frames"]), int(more.get("until", 1000000)))
		for r in int(more.get("times", 1)):
			for f in count - (1 if r > 0 else 0):
				frames.append(_frame(clip, f + (1 if r > 0 else 0)))
	if float(more.get("stride", 1.0)) != 1.0:
		_reach(frames, more["stride"])
	var runs: bool = more.has("gait") and more["gait"].has("run")
	FPS = 48.0 if runs else 24.0
	if more.has("gait"):
		frames = _gait(body, frames, more["gait"])
	if nm in STANDING:
		_feet_together(frames, 0.2 if body["rig"] in PEOPLE else 0.05)
	var n := frames.size()
	var k: float = body["leg"]
	var hips_rest: Vector3 = body["rest"]["hips"].origin
	var local := {}            # bone -> [Quaternion per frame]
	for b: String in BONES:
		local[b] = []
	var at := PackedVector3Array()
	var low := PackedFloat32Array()
	var palms: Array = []      # crawling: what carries the body per frame: the points of the left hand, of the right one
	var hips: Array[Basis] = []
	for f in n:
		var fr: Dictionary = frames[f]
		if more.get("arms", "") == "head":
			_arms_over_head(fr)
		if more.has("look"):   # over the shoulder, twice on the way round
			var u := float(f) / n
			_twist(fr, (smoothstep(0.12, 0.22, u) - smoothstep(0.36, 0.46, u)) * float(more["look"]) - (smoothstep(0.62, 0.72, u) - smoothstep(0.84, 0.94, u)) * float(more["look"]))
		var g := {"Root": body["rest"]["Root"]}
		for b: String in body["order"]:
			if not BONES.has(b):
				if b != "Root":   # tails: along with the hips (_tail)
					g[b] = (g[body["parent"][b]] as Transform3D) * (body["local"][b] as Transform3D)
				continue
			var turn: Quaternion = fr[BONES[b]] * (body["into_t"][b] as Quaternion)
			var basis := Basis(turn) * (body["rest"][b] as Transform3D).basis
			var par: Transform3D = g[body["parent"][b]]
			var pos: Vector3 = par * (body["local"][b] as Transform3D).origin
			if more.has("top") and TOP.has(b):   # (a runner leans: the gun must not)
				basis = Basis(basis.get_rotation_quaternion().slerp((body["tops"][more["top"]][b] as Transform3D).basis.get_rotation_quaternion(), TOP[b]))
			if b == "hips":
				pos = hips_rest + (fr["at"] - _src_rest["pelvis"]) * k
			g[b] = Transform3D(basis, pos)
			local[b].append((par.basis.inverse() * basis).get_rotation_quaternion())
		at.append(g["hips"].origin)
		hips.append(g["hips"].basis)
		var least := INF
		if nm == "crawl":
			palms.append([(g["handL"] as Transform3D) * (body["points"]["handL"] as PackedVector3Array), (g["handR"] as Transform3D) * (body["points"]["handR"] as PackedVector3Array)])
		for b: String in body["points"]:
			if not g.has(b) or b.begins_with("tail"):   # (a tail gives way: _tail)
				continue
			var leg := 0 if b == "footL" else (1 if b == "footR" else -1)
			if stand == "step" and leg < 0 and not b.begins_with("shin") or stand == "seat" and not (b.begins_with("thigh") or b == "hips"):
				continue
			for p: Vector3 in (g[b] as Transform3D) * (body["points"][b] as PackedVector3Array):
				least = minf(least, p.y)
		low.append(least)
	# onto the ground
	var clip_low := INF
	for v in low:
		clip_low = minf(clip_low, v)
	var down := _land(body, local, hips, at, low, n - 1) if stand == "run" and not runs else low
	for f in n:
		match stand:
			"step", "lie": at[f].y -= low[f]
			"run": at[f].y -= clip_low if runs else down[f]
			"clip": at[f].y -= clip_low
			"seat": at[f].y += float(body["seat"]) - clip_low
	if stand == "run":
		if not runs:
			_level(body, local, hips, at, n - 1)
	elif more.has("gait"):
		_glide(body, local, hips, at, n - 1)
	var speed := 0.0
	_left = Vector2.ZERO
	if nm.begins_with("walk") or nm.begins_with("run") or nm in ["stroll", "trot", "trot_aim", "jog", "crawl", "sneak", "moonwalk", "back_film", "rifle_walk", "rifle_run", "pistol_walk"]:
		var goes := _plant(body, local, hips, at, -1.0 if nm in ["moonwalk", "walk_back", "back_film"] else 1.0, not nm in ["crawl", "moonwalk"], _own_pace if more.has("gait") else float(more.get("pace", 0.0)) * k / 0.93, 2, 0.1 * k if stand == "run" else 0.0)
		speed = goes[0] if nm != "crawl" else _hands_go(palms, low)
		for f in n:
			at[f].y -= goes[4]
		_says += "%s %.2f m/s, slip %.0f -> %.0f %%%s  " % [nm, speed, goes[1] * 100.0, goes[2] * 100.0, ("" if goes[4] < 0.005 else ", %.0f cm lower" % (goes[4] * 100.0)) + (", up and down " + _bob if stand == "run" else "") + ("" if goes[3] == 0 else " (%d too far)" % goes[3])]
	var a := Animation.new()
	a.length = (n - 1) / FPS
	a.loop_mode = Animation.LOOP_NONE if more.get("once", false) else Animation.LOOP_LINEAR
	a.step = 1.0 / FPS
	a.set_meta("speed", snappedf(speed, 0.001))
	if speed > 0.0 and _left.y > 0.0:
		a.set_meta("left", _left)
	var tp := a.add_track(Animation.TYPE_POSITION_3D)
	a.track_set_path(tp, body["path"] + ":hips")
	for f in n:
		a.position_track_insert_key(tp, f / FPS, (body["rest"]["Root"] as Transform3D).affine_inverse() * at[f])   # (the hips hang on Root, which is turned)
	for b: String in BONES:
		var t := a.add_track(Animation.TYPE_ROTATION_3D)
		a.track_set_path(t, "%s:%s" % [body["path"], b])
		var was := Quaternion.IDENTITY
		for f in n:
			var q: Quaternion = local[b][f]
			if f > 0 and q.dot(was) < 0.0:
				q = -q
			was = q
			a.rotation_track_insert_key(t, f / FPS, q)
	if body["local"].has("tail0"):
		_tail(a, body, hips, at, stand != "free")
	if a.loop_mode == Animation.LOOP_LINEAR:
		_close(a)
	a.optimize(0.01, 0.01, 3)
	return a


## The last frame of a round is its first: what is left of a gap is spread over the last fifth.
func _close(a: Animation) -> void:
	for t in a.get_track_count():
		var n := a.track_get_key_count(t)
		if n < 6:
			continue
		var span := maxi(3, n / 5)
		if a.track_get_type(t) == Animation.TYPE_POSITION_3D:
			var gap: Vector3 = a.track_get_key_value(t, 0) - a.track_get_key_value(t, n - 1)
			for i in span:
				var j := n - span + i
				a.track_set_key_value(t, j, a.track_get_key_value(t, j) + gap * (float(i + 1) / span))
		else:
			var first: Quaternion = a.track_get_key_value(t, 0)
			var last: Quaternion = a.track_get_key_value(t, n - 1)
			if first.dot(last) < 0.0:
				first = -first
			var gap := last.inverse() * first
			for i in span:
				var j := n - span + i
				a.track_set_key_value(t, j, ((a.track_get_key_value(t, j) as Quaternion) * Quaternion.IDENTITY.slerp(gap, float(i + 1) / span)).normalized())


const TOP := {"spine": 0.5, "spine_02": 0.8, "chest": 1.0, "neck": 1.0, "head": 1.0, "clavicle_l": 1.0, "upperarmL": 1.0, "forearmL": 1.0, "handL": 1.0,
	"clavicle_r": 1.0, "upperarmR": 1.0, "forearmR": 1.0, "handR": 1.0}


## The poses made for this game that are still needed (tools/blender/build_humans.py, build_aliens.py) go into the same set, with a track
## for every bone: a bone without one keeps the turn the last movement gave it.
func _keep(lib: AnimationLibrary, body: Dictionary, only: PackedStringArray) -> void:
	for nm: String in {"film": "film", "sit": "sit", "aim": "aim", "talk": "talk_open"}:
		if not body["old"].has(nm) or not only.is_empty():
			continue
		var a: Animation = body["old"][nm]
		for b: String in BONES:
			if a.find_track("%s:%s" % [body["path"], b], Animation.TYPE_ROTATION_3D) < 0:
				var t := a.add_track(Animation.TYPE_ROTATION_3D)
				a.track_set_path(t, "%s:%s" % [body["path"], b])
				a.rotation_track_insert_key(t, 0.0, (body["local"][b] as Transform3D).basis.get_rotation_quaternion())
		if a.find_track(body["path"] + ":hips", Animation.TYPE_POSITION_3D) < 0:
			var t := a.add_track(Animation.TYPE_POSITION_3D)
			a.track_set_path(t, body["path"] + ":hips")
			a.position_track_insert_key(t, 0.0, (body["local"]["hips"] as Transform3D).origin)
		a.loop_mode = Animation.LOOP_LINEAR
		a.set_meta("speed", 0.0)
		lib.add_animation({"talk": "talk_open"}.get(nm, nm), a)


## Feet that stay where they are put down. While a foot is on the ground, the point of it that touches (heel first, then the ball) must go
## backwards under the body as fast as the ground does, no faster and no slower: the ankle is moved until it does, the leg bends after it
## (two bones, the knee stays on its side), and in the air the foot swings over from where it left to where it comes down.
## way: -1 = goes backwards. bend: false = only measure. pace: m/s it shall go (0 = as fast as its feet go anyway).
## Gives [m/s, slip before, slip after (metres a metre), how often a leg was too short, metres the hips have to come down for that].
func _plant(body: Dictionary, local: Dictionary, hips: Array[Basis], at: PackedVector3Array, way: float, bend := true, pace := 0.0, again := 2, lift := 0.0) -> Array:
	var m := hips.size() - 1   # (the last frame is the first again)
	var legs: Array = []
	for s: String in ["L", "R"]:
		legs.append(_leg(body, local, hips, at, s, m))
	# the speed: what the touching points do in the middle of their time on the ground
	var all: Array[float] = []
	for close: float in [0.02, 0.05, 0.1, 0.16]:   # (short steps in the air hardly touch it)
		all.clear()
		for leg: Dictionary in legs:
			for f in m:
				if leg["high"][f] < close and leg["goes"][f].z * way < 0.0:
					all.append(-leg["goes"][f].z * way)
		if all.size() >= 4:
			break
	if all.is_empty():
		return [0.0, 0.0, 0.0, 0, 0.0]
	all.sort()
	var speed: float = all[all.size() / 2]
	for tries in 4:   # (without the frames in which the foot is only just coming down or leaving)
		var sum := 0.0
		var many := 0.0
		for v in all:
			if v > speed * 0.6 and v < speed * 1.6:
				sum += v
				many += 1.0
		speed = sum / maxf(many, 1.0)
	if pace > 0.0:
		speed = pace
	var before := _slip(legs, speed, way, m)
	if not bend or speed < 0.05:
		return [speed, before, before, 0, 0.0]
	var short := 0
	var down := 0.0
	for leg: Dictionary in legs:
		var on := _touches(leg, speed, way, m)
		leg["by"] = null
		if not on.has(true) or not on.has(false):
			continue
		var start := 0
		while on[posmod(start - 1, m)] or not on[start]:
			start += 1
		# how far the ankle has to be from where the clip has it (on the ground: added up from step to step, half of it before, half after)
		var by := PackedVector3Array()
		by.resize(m)
		var runs: Array = []   # [first, last] frame of each time on the ground
		var f := 0
		while f < m:
			if not on[posmod(start + f, m)]:
				f += 1
				continue
			var a := f
			var c := Vector3.ZERO
			var mean := Vector3.ZERO
			var list := PackedVector3Array([c])
			while f < m and on[posmod(start + f, m)]:
				var g: Vector3 = leg["goes"][posmod(start + f, m)]
				c += Vector3(-g.x, 0, -speed * way - g.z) / FPS
				list.append(c)
				f += 1
			for v in list:
				mean += v / list.size()
			for i in list.size():
				by[posmod(start + a + i, m)] = list[i] - mean
			runs.append([a, a + list.size() - 1])
		if leg["side"] == "L":
			_left = Vector2(float(start) / m, runs.size())
		for i in runs.size():   # in the air
			var from: int = runs[i][1]
			var to: int = runs[(i + 1) % runs.size()][0] + (m if i + 1 == runs.size() else 0)
			for j in range(from + 1, to):
				var u := float(j - from) / (to - from)
				var go := by[posmod(start + from, m)].lerp(by[posmod(start + to, m)], smoothstep(0.0, 1.0, u))
				if lift > 0.0:   # (a runner's foot comes up at once: dragged along a finger over the ground it looks as if it slid)
					go.y = maxf(lift * minf(smoothstep(0.0, 0.3, u), 1.0 - smoothstep(0.72, 1.0, u)) - float(leg["high"][posmod(start + j, m)]), 0.0)
				by[posmod(start + j, m)] = go
		leg["by"] = by
		for j in m:   # a leg that would have to be longer than it is: the whole body goes a little lower
			var h: Vector3 = leg["hip"][j]
			var to: Vector3 = leg["ankle"][j] + by[j]
			var far: float = (h.distance_to(leg["knee"][j]) + (leg["knee"][j] as Vector3).distance_to(leg["ankle"][j])) * 0.9995
			var out := Vector2(h.x - to.x, h.z - to.z).length()
			if h.distance_to(to) > far and out < far:
				down = maxf(down, h.y - to.y - sqrt(far * far - out * out))
	down = minf(down, 0.07 * float(body["leg"]) / 0.93)
	for leg: Dictionary in legs:
		if leg["by"] == null:
			continue
		for j in m:
			short += _bend(body, local, hips, leg, j, leg["by"][j], down)
		for b: String in ["thigh", "shin", "foot"]:
			local[b + leg["side"]][m] = local[b + leg["side"]][0]
	var after: Array = []
	var lower := at.duplicate()
	for f in lower.size():
		lower[f].y -= down
	for s: String in ["L", "R"]:
		after.append(_leg(body, local, hips, lower, s, m))
	var left := _slip(after, speed, way, m)
	if left > 0.02 and again > 0:   # (another point of the foot touches now)
		var more := _plant(body, local, hips, lower, way, true, speed, again - 1, lift)
		return [speed, before, more[2], more[3], down + float(more[4])]
	return [speed, before, left, short, down]


## How fast somebody crawls: how far the hands that lie on the ground pull them in one round, m/s.
func _hands_go(palms: Array, low: PackedFloat32Array) -> float:
	var way := 0.0
	for s in 2:
		var least := INF
		for f in palms.size():
			for p: Vector3 in palms[f][s]:
				least = minf(least, p.y - low[f])
		for f in palms.size() - 1:
			var p: PackedVector3Array = palms[f][s]
			var q: PackedVector3Array = palms[f + 1][s]
			var best := 0
			for i in p.size():
				if p[i].y + q[i].y < p[best].y + q[best].y:
					best = i
			if p[best].y - low[f] < least + 0.05 and q[best].y - low[f + 1] < least + 0.05:
				way += maxf(p[best].z - q[best].z, 0.0)
	return way * FPS / (palms.size() - 1)


## A run, set down on the ground: whenever a foot carries the body it is ON it, in between the body sails as high as the clip has it. How far every
## frame goes down. (Set down as a whole by its one lowest moment, a trot touched the ground for a fiftieth of the time and hovered 11 cm over it.)
func _land(body: Dictionary, local: Dictionary, hips: Array[Basis], at: PackedVector3Array, low: PackedFloat32Array, m: int) -> PackedFloat32Array:
	var k: float = body["leg"]
	var on: Array = []
	on.resize(m)
	on.fill(false)
	for s: String in ["L", "R"]:
		var leg := _leg(body, local, hips, at, s, m)
		var back: Array = []   # how fast it goes back in each frame
		for f in m:
			back.append(-leg["goes"][f].z)
		var fast: float = back.max()
		var least := 0
		for f in m:
			if leg["high"][f] < leg["high"][least]:
				least = f
		var floor_: float = leg["high"][least]
		on[least] = true
		for way: Array in [[-1, 0.14], [1, 0.045]]:   # back to where it lands (it may still be up a little), on to where it leaves
			var f: int = posmod(least + int(way[0]), m)
			var steps := 0
			while steps < m / 2 and leg["high"][f] < floor_ + float(way[1]) * k and float(back[f]) > fast * 0.12:
				on[f] = true
				f = posmod(f + int(way[0]), m)
				steps += 1
	var out := PackedFloat32Array()
	out.resize(m + 1)
	for f in m:
		if on[f]:
			out[f] = low[f]
			continue
		var a := 1
		while not on[posmod(f - a, m)]:
			a += 1
		var b := 1
		while not on[(f + b) % m]:
			b += 1
		out[f] = minf(lerpf(low[posmod(f - a, m)], low[(f + b) % m], float(a) / (a + b)), low[f])
	out[m] = out[0]
	return out


## A runner's body goes up and down by a hand's breadth, no more: the legs take up the rest, the feet stay where they are. (Set down on every step the
## jog sat down with each landing.)
func _level(body: Dictionary, local: Dictionary, hips: Array[Basis], at: PackedVector3Array, m: int) -> void:
	var mean := 0.0
	var hi := -INF
	var lo := INF
	for f in m:
		mean += at[f].y / m
		hi = maxf(hi, at[f].y)
		lo = minf(lo, at[f].y)
	var most: float = 0.085 * float(body["leg"])
	_bob = "%.0f" % ((hi - lo) / float(body["leg"]) * 100.0)
	if hi - lo <= most:
		return
	var up := PackedFloat32Array()
	for f in m:
		up.append((at[f].y - mean) * (most / (hi - lo) - 1.0) - 0.01 * float(body["leg"]))
	for s: String in ["L", "R"]:
		var leg := _leg(body, local, hips, at, s, m)
		for f in m:
			_bend(body, local, hips, leg, f, Vector3.ZERO, -up[f])
		for b: String in ["thigh", "shin", "foot"]:
			local[b + s][m] = local[b + s][0]
	for f in m:
		at[f].y += up[f]
	at[m].y = at[0].y

var _left := Vector2.ZERO   # where in the last walk the left foot comes down (0..1), and how many times it does
var _own_pace := 0.0   # m/s the legs of the last _gait() go
var _bob := ""   # cm the body of the last run went up and down before


## Where one leg is in every frame, how high its lowest point is over the ground and how fast the point that touches goes.
func _leg(body: Dictionary, local: Dictionary, hips: Array[Basis], at: PackedVector3Array, s: String, m: int) -> Dictionary:
	var out := {"side": s, "hip": [], "knee": [], "ankle": [], "thigh": [], "shin": [], "foot": [], "high": PackedFloat32Array(), "goes": PackedVector3Array()}
	var pts: Array = []
	for f in m:
		var th := Transform3D(hips[f], at[f]) * Transform3D(Basis(local["thigh" + s][f] as Quaternion), (body["local"]["thigh" + s] as Transform3D).origin)
		var sh := th * Transform3D(Basis(local["shin" + s][f] as Quaternion), (body["local"]["shin" + s] as Transform3D).origin)
		var fo := sh * Transform3D(Basis(local["foot" + s][f] as Quaternion), (body["local"]["foot" + s] as Transform3D).origin)
		out["hip"].append(th.origin)
		out["knee"].append(sh.origin)
		out["ankle"].append(fo.origin)
		out["thigh"].append(th.basis)
		out["shin"].append(sh.basis)
		out["foot"].append(fo.basis)
		pts.append(fo * (body["points"]["foot" + s] as PackedVector3Array))
	for f in m:
		var p: PackedVector3Array = pts[f]
		var q: PackedVector3Array = pts[(f + 1) % m]
		var best := 0
		for i in p.size():
			if p[i].y + q[i].y < p[best].y + q[best].y:
				best = i
		out["high"].append(maxf(p[best].y, q[best].y))
		out["goes"].append((q[best] - p[best]) * FPS)
	return out


## Frames in which this foot carries the body: on the ground and going back with it; single frames in between belong to it.
func _touches(leg: Dictionary, speed: float, way: float, m: int) -> Array:
	var on: Array = []
	var ground := INF
	for h: float in leg["high"]:
		ground = minf(ground, h)
	for f in m:
		on.append(leg["high"][f] < maxf(ground, 0.0) + 0.03 and -leg["goes"][f].z * way > speed * 0.3)
	for f in m:
		if not on[f] and on[posmod(f - 1, m)] and on[(f + 1) % m]:
			on[f] = true
	for f in m:
		if on[f] and not on[posmod(f - 1, m)] and not on[(f + 1) % m]:
			on[f] = false
	return on


## How much of the way the touching points slip, metres a metre.
func _slip(legs: Array, speed: float, way: float, m: int) -> float:
	var off := 0.0
	var many := 0.0
	for leg: Dictionary in legs:
		var on := _touches(leg, speed, way, m)
		for f in m:
			if on[f]:
				var g: Vector3 = leg["goes"][f]
				off += Vector2(g.x, g.z + speed * way).length()
				many += 1.0
	return off / maxf(many, 1.0) / maxf(speed, 0.01)


## Moves an ankle by so much (the hips have come down by `down`) and bends the leg after it; the foot keeps its angle to the ground. 1 = the leg
## was too short for it.
func _bend(_body_: Dictionary, local: Dictionary, hips: Array[Basis], leg: Dictionary, f: int, by: Vector3, down: float) -> int:
	var h: Vector3 = leg["hip"][f] - Vector3(0, down, 0)
	var k: Vector3 = leg["knee"][f] - Vector3(0, down, 0)
	var a: Vector3 = leg["ankle"][f] - Vector3(0, down, 0)
	var l1 := h.distance_to(k)
	var l2 := k.distance_to(a)
	var to := a + by + Vector3(0, down, 0)
	var d := h.distance_to(to)
	var far := (l1 + l2) * 0.9995
	var short := 0
	if d > far:
		if d > far + 0.004:
			short = 1
		to = h + (to - h) * (far / d)
		d = far
	var dir := (to - h) / d
	var old := (a - h).normalized()
	var side := k - h - old * (k - h).dot(old)   # which way the knee points
	if side.length() < 0.004:
		side = Vector3(0, 0, 1)
	side = (side - dir * side.dot(dir)).normalized()
	var along := (l1 * l1 - l2 * l2 + d * d) / (2.0 * d)
	var knee := h + dir * along + side * sqrt(maxf(l1 * l1 - along * along, 0.0))
	var th: Basis = Basis(Quaternion((k - h).normalized(), (knee - h).normalized())) * (leg["thigh"][f] as Basis)
	var sh: Basis = Basis(Quaternion((a - k).normalized(), (to - knee).normalized())) * (leg["shin"][f] as Basis)
	var s: String = leg["side"]
	local["thigh" + s][f] = ((hips[f] as Basis).inverse() * th).get_rotation_quaternion()
	local["shin" + s][f] = (th.inverse() * sh).get_rotation_quaternion()
	local["foot" + s][f] = (sh.inverse() * (leg["foot"][f] as Basis)).get_rotation_quaternion()
	return short


## The same for a walk made by hand (the agents'): its legs are taken frame by frame, planted and written back.
func _plant_old(a: Animation, body: Dictionary) -> float:
	var n := int(roundf(a.length * FPS)) + 1
	var tracks := {}
	for b: String in BONES:
		tracks[b] = a.find_track("%s:%s" % [body["path"], b], Animation.TYPE_ROTATION_3D)
	var place := a.find_track(body["path"] + ":hips", Animation.TYPE_POSITION_3D)
	var root: Transform3D = body["rest"]["Root"]
	var local := {}
	var hips: Array[Basis] = []
	var at := PackedVector3Array()
	var low := INF
	for f in n:
		var t := minf(f / FPS, a.length) if f < n - 1 else 0.0
		for b: String in BONES:
			(local.get_or_add(b, []) as Array).append(a.rotation_track_interpolate(tracks[b], t))
		var g := root * Transform3D(Basis(local["hips"][f] as Quaternion), a.position_track_interpolate(place, t))
		hips.append(g.basis)
		at.append(g.origin)
	for s: String in ["L", "R"]:
		for h: float in _leg(body, local, hips, at, s, n - 1)["high"]:
			low = minf(low, h)
	for f in n:
		at[f].y -= low
	var goes := _plant(body, local, hips, at, 1.0)
	for f in n:
		at[f].y -= goes[4]
	_says += "walk_suit %.2f m/s, slip %.0f -> %.0f %%  " % [goes[0], goes[1] * 100.0, goes[2] * 100.0]
	for b: String in ["thighL", "shinL", "footL", "thighR", "shinR", "footR"]:
		for i in range(a.track_get_key_count(tracks[b]) - 1, -1, -1):
			a.track_remove_key(tracks[b], i)
		var was := Quaternion.IDENTITY
		for f in n:
			var q: Quaternion = local[b][f]
			if f > 0 and q.dot(was) < 0.0:
				q = -q
			was = q
			a.rotation_track_insert_key(tracks[b], minf(f / FPS, a.length), q)
	for i in range(a.track_get_key_count(place) - 1, -1, -1):
		a.track_remove_key(place, i)
	for f in n:
		a.position_track_insert_key(place, minf(f / FPS, a.length), root.affine_inverse() * at[f])
	return snappedf(goes[0], 0.001)


## How high the underside of the thighs is in the old "sit" pose.
func _under(body: Dictionary) -> float:
	var sit: Animation = body["old"]["sit"]
	var g := {}
	var least := INF
	for b: String in body["order"]:
		var l: Transform3D = body["local"][b]
		var t := sit.find_track("%s:%s" % [body["path"], b], Animation.TYPE_ROTATION_3D)
		if t >= 0:
			l.basis = Basis(sit.rotation_track_interpolate(t, 0.0))
		t = sit.find_track("%s:%s" % [body["path"], b], Animation.TYPE_POSITION_3D)
		if t >= 0:
			l.origin = sit.position_track_interpolate(t, 0.0)
		g[b] = (g[body["parent"][b]] as Transform3D) * l if body["parent"][b] != "" else l
		if b.begins_with("thigh") or b == "hips":
			for p: Vector3 in (g[b] as Transform3D) * (body["points"][b] as PackedVector3Array):
				least = minf(least, p.y)
	return least


const STANDING := ["idle", "stand_a", "arms_folded", "listen", "talk", "phone", "greet", "nod", "no", "yes", "clap", "sing", "interact", "pick_table", "bow", "salute"]


## The clips stand with their feet well apart: less of that (k: how much of it stays).
func _feet_together(frames: Array, k: float) -> void:
	for s: String in ["l", "r"]:
		var out := 0.0
		for fr: Dictionary in frames:
			var leg: Vector3 = fr["thigh_" + s] * (_src_rest["calf_" + s] - _src_rest["thigh_" + s]) + fr["calf_" + s] * (_src_rest["foot_" + s] - _src_rest["calf_" + s])
			out += atan2(leg.x, -leg.y) / frames.size()
		for fr: Dictionary in frames:
			for b: String in ["thigh_", "calf_"]:
				fr[b + s] = Quaternion(Vector3.BACK, -out * (1.0 - k)) * (fr[b + s] as Quaternion)


## People's legs, one round from the moment a heel comes down, every twentieth of it: the thigh from straight down (+ ahead), how far the knee
## is bent, the foot against the ground (+ toes up). The middle of what gait laboratories measure on walkers at 1.3 m/s;
## the feet of our figures have no toe joint, so they leave the ground over their tip.
const WALKING := [
	[23.5, 22.7, 21.0, 16.3, 11.0, 4.4, -2.0, -7.7, -12.3, -16.0, -18.6, -16.2, -9.5, -0.5, 8.5, 16.5, 22.5, 26.5, 27.5, 26.0],
	[5.0, 11.9, 17.0, 17.4, 16.0, 12.5, 9.2, 7.3, 6.0, 8.0, 12.4, 23.0, 38.0, 53.0, 61.0, 60.0, 50.0, 34.0, 17.0, 5.5],
	[17.0, 5.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, -3.5, -8.5, -13.0, -27.0, -50.0, -60.0, -54.0, -40.0, -24.0, -8.0, 6.0, 14.0]]
## and people who run, at five speeds: m/s, seconds a round, metres the body goes on while a foot stays put, metres the tip of that foot is ahead of the
## hip when it lands, degrees it points down when it leaves, the highest thigh, the most bent knee, metres the hips are lower than standing when
## the foot leaves and in the middle of the step. (A man's legs; longer ones in proportion.)
const RUNS := [
	[2.2, 0.78, 0.60, 0.34, 44.0, 33.0, 82.0, 0.004, 0.056],
	[3.4, 0.72, 0.71, 0.36, 52.0, 42.0, 95.0, 0.010, 0.064],
	[4.5, 0.67, 0.78, 0.37, 57.0, 49.0, 104.0, 0.018, 0.070],
	[5.6, 0.62, 0.82, 0.38, 61.0, 57.0, 113.0, 0.026, 0.074],
	[7.2, 0.55, 0.84, 0.38, 64.0, 67.0, 124.0, 0.036, 0.080]]


## The value of one of those lines at u rounds.
func _curve(line: Array, u: float) -> float:
	var n := line.size()
	var x := fposmod(u, 1.0) * n
	var i := int(x)
	return cubic_interpolate(line[i % n], line[(i + 1) % n], line[posmod(i - 1, n)], line[(i + 2) % n], x - i)


## How far a thigh points ahead, radians.
func _ahead(fr: Dictionary, s: String) -> float:
	var d: Vector3 = fr["thigh_" + s] * _dir("thigh_" + s)
	return atan2(d.z, -d.y)


## (jog_arms: degrees, the middle of the upper arm's swing against straight down, how far it swings to either side, how bent the elbow is, how far the
## elbows stand out from the body, how far the forearms point to its middle. The pack's joggers held their elbows 45 degrees out.)
## A clip with people's own legs under it (see the RULE above MOVES), in step with its arms, and as quick as such legs go.
func _gait(body: Dictionary, frames: Array, g: Dictionary) -> Array:
	var m := frames.size() - 1
	var back: bool = g.get("back", false)
	var k: float = body["leg"] / 0.93
	# heel and toes against the ankle, for the clearance of the foot that swings through
	var sole := {}
	for s: String in ["L", "R"]:
		sole[s] = Transform3D((body["rest"]["foot" + s] as Transform3D).basis, Vector3.ZERO) * (body["points"]["foot" + s] as PackedVector3Array)
	var l1: float = (body["rest"]["thighL"].origin as Vector3).distance_to(body["rest"]["shinL"].origin)
	var l2: float = (body["rest"]["shinL"].origin as Vector3).distance_to(body["rest"]["footL"].origin)
	var run: Dictionary = _runner(g["run"], l1, l2, sole["L"], k) if g.has("run") else {}
	var table: Array = run["table"] if g.has("run") else WALKING
	# where the clip is in its step: how its thighs swing against each other
	var rounds := 1
	var clip := Vector2.ZERO
	for r: int in [1, 2, 3]:
		var c := Vector2.ZERO
		for f in m:
			c += Vector2.from_angle(TAU * r * f / m) * (_ahead(frames[f], "l") - _ahead(frames[f], "r"))
		if c.length() > clip.length() * 1.2:
			clip = c
			rounds = r
	var own := Vector2.ZERO
	for i in 100:
		own += Vector2.from_angle(TAU * i * 0.01) * (_curve(table[0], i * 0.01) - _curve(table[0], i * 0.01 + 0.5))
	var off := (own.angle() + clip.angle()) / TAU if back else (own.angle() - clip.angle()) / TAU
	var n := maxi(roundi(float(run.get("time", g.get("time", 1.1))) * sqrt(k) * rounds * FPS), 10)
	var wide: float = g.get("wide", 1.0)
	var crouch: float = g.get("crouch", 0.0)
	var mid := 0.0
	for v: float in table[0]:
		mid += v / table[0].size()
	# how fast it goes: what the foot on the ground does under the hip, the point of it that touches
	var way := 0.0
	var was := {}
	for i in 21:
		var u := lerpf(0.08, 0.38, i / 20.0)
		var th := deg_to_rad(mid + (_curve(table[0], u) - mid) * wide + crouch * 0.5)
		var sh := th - deg_to_rad(_curve(table[1], u) * lerpf(1.0, wide, 0.5) + crouch)
		var ankle := Vector3(0, -l1 * cos(th) - l2 * cos(sh), l1 * sin(th) + l2 * sin(sh))
		var turn := Quaternion(Vector3.RIGHT, -deg_to_rad(_curve(table[2], u) * lerpf(1.0, wide, 0.8)))
		var pts := PackedVector3Array()
		for p: Vector3 in sole["L"]:
			pts.append(ankle + turn * p)
		if i > 0:
			var best := 0
			for j in pts.size():
				if pts[j].y + was["pts"][j].y < pts[best].y + was["pts"][best].y:
					best = j
			way += was["pts"][best].z - pts[best].z
		was["pts"] = pts
	_own_pace = way / (0.3 * n / FPS / rounds)
	if not run.is_empty():
		_own_pace = float(g["run"]) * float(run["time"]) * rounds * k * FPS / n   # (as far in one round as it is meant to get)
	# how the clip holds itself: its back and its head, on the whole round
	var back_lean := 0.0
	var head_lean := 0.0
	for f in m:
		back_lean += _pitch(frames[f]["spine_03"]) / m
		head_lean += _pitch(frames[f]["head"]) / m
	var straight := Quaternion(Vector3.RIGHT, deg_to_rad(float(g.get("lean", 3.0))) - back_lean)
	var ahead := Quaternion(Vector3.RIGHT, deg_to_rad(float(g["head"])) - head_lean if g.has("head") else 0.0)
	if g.has("calm"):
		_calm(frames, g["calm"])
	if g.has("arms"):
		_swing_arms(frames, straight, g["arms"][0], g["arms"][1], g["arms"][2])
	var apart: float = g.get("apart", -1.6)   # (feet nearer to the line they walk along than the hips are)
	var limp: bool = g.get("limp", false)
	var out: Array = []
	for i in n + 1:
		var x := float(i) / n * m
		var a: Dictionary = frames[mini(int(x), m)]
		var b: Dictionary = frames[mini(int(x) + 1, m)]
		var fr := {}
		for bone: String in a:
			fr[bone] = (a[bone] as Vector3).lerp(b[bone], x - int(x)) if bone == "at" else (a[bone] as Quaternion).slerp(b[bone], x - int(x))
		for bone: String in ["spine_01", "spine_02", "spine_03", "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l", "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r"]:
			fr[bone] = (Quaternion.IDENTITY.slerp(straight, 0.5) if bone == "spine_01" else straight) * (fr[bone] as Quaternion)
		fr["neck_01"] = Quaternion.IDENTITY.slerp(ahead, 0.5) * (fr["neck_01"] as Quaternion)
		fr["head"] = ahead * (fr["head"] as Quaternion)
		var at: Vector3 = _src_rest["pelvis"]
		fr["at"] = Vector3(at.x + (fr["at"].x - at.x) * 0.7, at.y, at.z)
		if not run.is_empty():
			fr["at"].y += _curve(table[3], off + rounds * float(i) / n) / float(body["leg"])
		var legs := {}
		for s: Array in [["l", "L", 0.0], ["r", "R", 0.5]]:
			var sore: float = 1.0 if limp and s[1] == "R" else 0.0   # (stiff, and off the ground again as soon as can be)
			var u := fposmod(off + (-1.0 if back else 1.0) * rounds * float(i) / n + float(s[2]) + 0.07 * sore, 1.0)
			var knee := _curve(table[1], u) * lerpf(1.0, wide, 0.5) * (1.0 - 0.4 * sore) + crouch * (1.0 + 0.5 * sore)
			legs[s[1]] = [mid + (_curve(table[0], u) - mid) * wide * (1.0 - 0.25 * sore) + crouch * 0.5, knee, _curve(table[2], u) * lerpf(1.0, wide, 0.8), u]
		if run.is_empty():   # the toes of the foot that swings through stay clear of the ground: they come up, if need be the knee bends a little more
			var low := {}
			for s: String in legs:
				low[s] = _lowest(legs[s], sole[s], l1, l2)
			var ground := INF
			for s: String in legs:
				if legs[s][3] < 0.6:
					ground = minf(ground, low[s])
			for s: String in legs:
				var u: float = legs[s][3]
				if u < 0.64 or u > 0.98:
					continue
				var clear := 0.018 * k * smoothstep(0.64, 0.72, u) * (1.0 - smoothstep(0.92, 0.98, u))
				for tries in 40:
					if _lowest(legs[s], sole[s], l1, l2) >= ground + clear:
						break
					if legs[s][2] < legs[s][0] - legs[s][1] + 9.0:
						legs[s][2] += 1.0
					else:
						legs[s][1] += 1.0
						legs[s][0] += 0.4
						legs[s][2] -= 0.6
		for s: Array in [["l", "L", 1.0], ["r", "R", -1.0]]:
			var leg: Array = legs[s[1]]
			var inward := Quaternion(Vector3.BACK, deg_to_rad(apart * float(s[2])))
			var th: Vector3 = _dir("thigh_" + s[0])   # (the T-pose stands with its knees a little bent: what counts is where the bones really point)
			var ca: Vector3 = _dir("calf_" + s[0])
			fr["thigh_" + s[0]] = inward * Quaternion(Vector3.RIGHT, atan2(th.z, -th.y) - deg_to_rad(leg[0]))
			fr["calf_" + s[0]] = inward * Quaternion(Vector3.RIGHT, atan2(ca.z, -ca.y) - deg_to_rad(leg[0] - leg[1]))
			fr["foot_" + s[0]] = Quaternion(Vector3.UP, deg_to_rad(6.0 * float(s[2]))) * Quaternion(Vector3.RIGHT, -deg_to_rad(leg[2]))
		if g.has("jog_arms"):
			var w: Array = g["jog_arms"]
			for s: Array in [["l", "R", 1.0], ["r", "L", -1.0]]:   # each arm goes ahead with the other side's leg
				var c := cos(TAU * (float(legs[s[1]][3]) - 0.86))
				var upper := deg_to_rad(float(w[0]) + float(w[1]) * c)
				var fore := upper + deg_to_rad(float(w[2]) + 9.0 * c)
				var wide_ := deg_to_rad(w[3])
				var inside_ := deg_to_rad(float(w[4]) * (0.7 + 0.5 * c))
				_aim(fr, "upperarm_" + s[0], "clavicle_" + s[0], Vector3(s[2] * sin(wide_), -cos(wide_) * cos(upper), cos(wide_) * sin(upper)))
				_aim(fr, "lowerarm_" + s[0], "upperarm_" + s[0], Vector3(-s[2] * sin(inside_), -cos(inside_) * cos(fore), cos(inside_) * sin(fore)))
				fr["hand_" + s[0]] = fr["lowerarm_" + s[0]]
		out.append(fr)
	return out


## A clip whose shoulders swing far more than anybody's (the pack's jog: 44 degrees to either side, the chest 10 cm from left to right; people who jog
## turn them by 10 to 15): only k of that stays, and the arms
## go along with the chest they hang from.
func _calm(frames: Array, k: float) -> void:
	var mean := {}
	for b: String in ["spine_01", "spine_02", "spine_03", "neck_01", "head"]:
		var first: Quaternion = frames[0][b]
		var sum := Vector4.ZERO
		for f in frames.size() - 1:
			var q: Quaternion = frames[f][b]
			sum += Vector4(q.x, q.y, q.z, q.w) * (1.0 if q.dot(first) >= 0.0 else -1.0)
		sum = sum.normalized()
		mean[b] = Quaternion(Vector3.RIGHT, _pitch(Quaternion(sum.x, sum.y, sum.z, sum.w)))   # (upright, not leaning to one side)
	for fr: Dictionary in frames:
		var was: Quaternion = fr["spine_03"]
		for b: String in mean:
			fr[b] = (mean[b] as Quaternion).slerp(fr[b], k)
		var go: Quaternion = fr["spine_03"] * was.inverse()
		for arm: String in ["clavicle_l", "upperarm_l", "lowerarm_l", "hand_l", "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r"]:
			fr[arm] = go * (fr[arm] as Quaternion)


## Arms that swing as arms hang, against the back they hang from: on the whole `mid` degrees ahead of straight down, `swing` to either side of
## that, the elbows bent by `bent`. (The clips walk with their hands held out in front of them.)
func _swing_arms(frames: Array, straight: Quaternion, mid: float, swing: float, bent: float) -> void:
	var lean := _pitch(straight)
	for s: String in ["_l", "_r"]:
		var upper := PackedFloat32Array()
		var elbow := PackedFloat32Array()
		for fr: Dictionary in frames:
			var u: Vector3 = fr["upperarm" + s] * _dir("upperarm" + s)
			var l: Vector3 = fr["lowerarm" + s] * _dir("lowerarm" + s)
			upper.append(atan2(u.z, -u.y))
			elbow.append(wrapf(atan2(l.z, -l.y) - upper[-1], -PI, PI))
		var mean := Vector2.ZERO
		var lo := Vector2(INF, INF)
		var hi := -lo
		for f in frames.size():
			var v := Vector2(upper[f], elbow[f])
			mean += v / frames.size()
			lo = lo.min(v)
			hi = hi.max(v)
		var k := Vector2(deg_to_rad(swing) * 2.0 / maxf(hi.x - lo.x, 0.01), deg_to_rad(bent) / maxf(hi.y - lo.y, 0.01)).min(Vector2(1.6, 1.0))
		for f in frames.size():
			var a := deg_to_rad(mid) + (upper[f] - mean.x) * k.x + lean - upper[f]   # (straight turns them back with the body)
			var b := a + deg_to_rad(bent) + (elbow[f] - mean.y) * k.y - elbow[f]
			frames[f]["upperarm" + s] = Quaternion(Vector3.RIGHT, -a) * (frames[f]["upperarm" + s] as Quaternion)
			for bone: String in ["lowerarm", "hand"]:
				frames[f][bone + s] = Quaternion(Vector3.RIGHT, -b) * (frames[f][bone + s] as Quaternion)


## One round of somebody who runs at v m/s (RUNS), from the moment a foot lands: {"time", "table": thigh, knee, foot as in WALKING, metres the hips are
## higher than standing}. While the foot is on the ground the leg follows it, in the air it swings through; the body flies as gravity has it.
func _runner(v: float, l1: float, l2: float, sole: PackedVector3Array, k: float) -> Dictionary:
	var c: Array = RUNS[0].duplicate()
	for i in RUNS.size() - 1:
		if v >= RUNS[i][0]:
			for j in c.size():
				c[j] = lerpf(RUNS[i][j], RUNS[i + 1][j], clampf((v - RUNS[i][0]) / (RUNS[i + 1][0] - RUNS[i][0]), 0.0, 1.0))
	var on: float = c[2] / (v * c[1])
	var flat := INF
	for p in sole:
		flat = minf(flat, p.y)
	var tip := Vector3(0, 0, -INF)
	var heel := Vector3(0, 0, INF)
	for p in sole:
		if p.y < flat + 0.03 * k:
			tip = p if p.z > tip.z else tip
			heel = p if p.z < heel.z else heel
	var stands := (l1 + l2) * 0.998 - flat
	var n := 200
	var table := [[], [], [], []]
	var leaves := int(roundf(on * n))
	for i in leaves + 1:
		var s := float(i) / leaves
		var pitch := lerpf(6.0, -1.0, clampf((v - 2.2) / 5.0, 0.0, 1.0)) * (1.0 - smoothstep(0.0, 0.16, s)) - float(c[4]) * pow(maxf(s - 0.42, 0.0) / 0.58, 1.6)
		var turn := Quaternion(Vector3.RIGHT, -deg_to_rad(pitch))
		var low := INF
		for p in sole:
			low = minf(low, (turn * p).y)
		var holds := heel if pitch > 0.0 else tip
		var ankle := Vector2((float(c[3]) - float(c[2]) * s) * k + holds.z - tip.z - (turn * holds).z, -low)
		var hip := stands - lerpf(c[7], c[8], sin(PI * s)) * k
		var to := Vector2(ankle.x, hip - ankle.y)   # (ahead, down)
		var d := minf(to.length(), (l1 + l2) * 0.998)
		var knee := PI - acos(clampf((l1 * l1 + l2 * l2 - d * d) / (2.0 * l1 * l2), -1.0, 1.0))
		var thigh := atan2(to.x, to.y) + acos(clampf((l1 * l1 + d * d - l2 * l2) / (2.0 * l1 * d), -1.0, 1.0))
		table[0].append(rad_to_deg(thigh))
		table[1].append(rad_to_deg(knee))
		table[2].append(pitch)
	var a := [table[0][-1], table[1][-1], table[2][-1]]
	var b := [table[0][0], table[1][0], table[2][0]]
	var up: float = c[5]
	var bent: float = c[6]
	var ways := [
		[[0.0, a[0]], [0.1, a[0] - 1.0], [0.36, lerpf(a[0], up, 0.52)], [0.6, up * 0.96], [0.72, up], [0.88, lerpf(up, b[0], 0.55)], [1.0, b[0]]],
		[[0.0, a[1]], [0.14, lerpf(a[1], bent, 0.42)], [0.28, lerpf(a[1], bent, 0.85)], [0.4, bent], [0.52, bent * 0.94], [0.66, bent * 0.7], [0.82, lerpf(bent, b[1], 0.74)], [0.93, lerpf(bent, b[1], 0.98)], [1.0, b[1]]],
		[[0.0, a[2] - a[0] + a[1]], [0.2, -14.0], [0.45, -4.0], [0.75, 3.0], [1.0, b[2] - b[0] + b[1]]]]   # (the foot against the shin)
	var step := 1.0 / (n - leaves)
	for i in range(leaves + 1, n):
		var q := float(i - leaves) * step
		var now := []
		for w in 3:
			var keys: Array = ways[w]
			var j := 0
			while j < keys.size() - 2 and q > keys[j + 1][0]:
				j += 1
			var before: Array = keys[j - 1] if j > 0 else [-step * 4.0, table[0][leaves - 4] if w == 0 else (table[1][leaves - 4] if w == 1 else table[2][leaves - 4] - table[0][leaves - 4] + table[1][leaves - 4])]
			var after: Array = keys[j + 2] if j + 2 < keys.size() else [1.0 + step * 4.0, table[0][4] if w == 0 else (table[1][4] if w == 1 else table[2][4] - table[0][4] + table[1][4])]
			var t0: float = keys[j][0]
			now.append(cubic_interpolate_in_time(keys[j][1], keys[j + 1][1], before[1], after[1], (q - t0) / (float(keys[j + 1][0]) - t0), float(keys[j + 1][0]) - t0, float(before[0]) - t0, float(after[0]) - t0))
		table[0].append(now[0])
		table[1].append(now[1])
		table[2].append(now[0] - now[1] + now[2])
	for i in n:
		var u := fposmod(float(i) / n, 0.5)
		if u <= on:
			table[3].append(-lerpf(c[7], c[8], sin(PI * u / on)) * k)
		else:
			var t := (u - on) * float(c[1])
			table[3].append((-float(c[7]) + 4.905 * t * ((0.5 - on) * float(c[1]) - t)) * k)
	return {"time": c[1], "table": table}


## How far a bone leans forward, radians.
func _pitch(q: Quaternion) -> float:
	var up := q * Vector3.UP
	return atan2(up.z, up.y)


## How deep the lowest point of a foot is under the hip.
func _lowest(leg: Array, sole: PackedVector3Array, l1: float, l2: float) -> float:
	var y := -l1 * cos(deg_to_rad(leg[0])) - l2 * cos(deg_to_rad(leg[0] - leg[1]))
	var turn := Quaternion(Vector3.RIGHT, -deg_to_rad(leg[2]))
	var least := INF
	for p in sole:
		least = minf(least, (turn * p).y)
	return y + least


## Somebody who walks goes up and down like a slow wave, twice in a round (highest over the standing leg): what the feet made of it is smoothed to
## that, and the legs take up the difference.
func _glide(body: Dictionary, local: Dictionary, hips: Array[Basis], at: PackedVector3Array, m: int) -> void:
	var mean := 0.0
	var wave := Vector2.ZERO
	var hi := -INF
	var lo := INF
	for f in m:
		mean += at[f].y / m
		wave += Vector2.from_angle(TAU * 2.0 * f / m) * at[f].y * 2.0 / m
		hi = maxf(hi, at[f].y)
		lo = minf(lo, at[f].y)
	var k: float = body["leg"]
	_bob = "%.1f" % ((hi - lo) / k * 100.0)
	wave = wave.limit_length(0.022 * k)
	var up := PackedFloat32Array()
	var least := 0.0
	for f in m:
		up.append(mean + wave.dot(Vector2.from_angle(TAU * 2.0 * f / m)) - at[f].y)
		least = maxf(least, up[-1])
	for s: String in ["L", "R"]:
		var leg := _leg(body, local, hips, at, s, m)
		for f in m:
			_bend(body, local, hips, leg, f, Vector3.ZERO, -(up[f] - least * 0.35))
		for b: String in ["thigh", "shin", "foot"]:
			local[b + s][m] = local[b + s][0]
	for f in m:
		at[f].y += up[f] - least * 0.35
	at[m].y = at[0].y


## Longer steps: each thigh swings further from its middle, the shin goes along, the foot half as much.
func _reach(frames: Array, k: float) -> void:
	for s: String in ["l", "r"]:
		var mid := 0.0
		var swing := PackedFloat32Array()
		for fr: Dictionary in frames:
			var d: Vector3 = fr["thigh_" + s] * _dir("thigh_" + s)
			swing.append(atan2(d.z, -d.y))
			mid += swing[-1] / frames.size()
		for f in frames.size():
			var more := (swing[f] - mid) * (k - 1.0)
			for b: Array in [["thigh_", 1.0], ["calf_", 1.0], ["foot_", 0.5]]:
				frames[f][b[0] + s] = Quaternion(Vector3.RIGHT, -more * float(b[1])) * (frames[f][b[0] + s] as Quaternion)


## A reptilian's tail swings along: wide and quick when walking, slow when standing.
func _tail(a: Animation, body: Dictionary, hips: Array[Basis], at: PackedVector3Array, ground: bool) -> void:
	var moving: bool = a.get_meta("speed") > 0.0
	var turns := 1.0 if moving else maxf(1.0, roundf(a.length / 3.0))
	var n := hips.size()
	var tracks: Array[int] = []
	for i in 3:
		tracks.append(a.add_track(Animation.TYPE_ROTATION_3D))
		a.track_set_path(tracks[i], "%s:tail%d" % [body["path"], i])
	for f in n:
		var par := Transform3D(hips[f], at[f])
		for i in 3:
			var l: Transform3D = body["local"]["tail%d" % i]
			var side: Vector3 = ((body["rest"]["tail%d" % i] as Transform3D).basis.inverse() * Vector3.UP).normalized()   # swing sideways: about "up"
			var big := ([0.2, 0.3, 0.4] if moving else [0.08, 0.16, 0.24])[i] as float
			var g := par * Transform3D(Basis(l.basis.get_rotation_quaternion() * Quaternion(side, big * sin(TAU * (turns * f / maxf(n - 1, 1) - i * 0.14)))), l.origin)
			if ground:   # its owner lies down: it bends, and lies along the floor behind them
				for tries in 6:
					var low := Vector3(0, INF, 0)
					for p: Vector3 in g * (body["points"]["tail%d" % i] as PackedVector3Array):
						if p.y < low.y:
							low = p
					if low.y > -0.004:
						break
					var arm := low - g.origin
					var across := arm.cross(Vector3.UP)
					if across.length() < 0.05 * arm.length():   # (straight down: along the legs)
						across = (hips[f] * Vector3.DOWN).cross(Vector3.UP)
					var far := arm.length()
					var up_to := asin(clampf(-(g.origin.y - 0.002) / far, -0.99, 0.99)) - asin(clampf(arm.y / far, -1.0, 1.0))
					g.basis = Basis(across.normalized(), maxf(up_to, 0.02)) * g.basis
			a.rotation_track_insert_key(tracks[i], f / FPS, (par.basis.orthonormalized().inverse() * g.basis.orthonormalized()).get_rotation_quaternion())
			par = g


# ---------------------------------------------------------------- changes to a clip

## Chest, neck, head and arms turn about the upright: looking over the shoulder.
func _twist(fr: Dictionary, k: float) -> void:
	var by := 0.0
	for b: Array in [["spine_02", 0.25], ["spine_03", 0.35], ["neck_01", 0.5], ["head", 0.75]]:
		by += float(b[1]) * k
		var turn := Quaternion(Vector3.UP, by)
		fr[b[0]] = turn * fr[b[0]]
		if b[0] == "spine_03":
			for arm: String in ["clavicle_l", "upperarm_l", "lowerarm_l", "hand_l", "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r"]:
				fr[arm] = turn * fr[arm]


## Their bone's direction in the T-pose.
func _dir(b: String) -> Vector3:
	var far: String = {"upperarm": "lowerarm", "lowerarm": "hand", "thigh": "calf", "calf": "foot"}[b.get_slice("_", 0)] + "_" + b.get_slice("_", 1)
	return (_src_rest[far] - _src_rest[b]).normalized()


## Points a limb somewhere (skeleton axes), starting from how its parent has turned it.
func _aim(fr: Dictionary, b: String, parent: String, to: Vector3) -> void:
	var now: Quaternion = fr[parent]
	fr[b] = Quaternion((now * _dir(b)).normalized(), to.normalized()) * now


func _arms_over_head(fr: Dictionary) -> void:
	for s: Array in [["l", 1.0], ["r", -1.0]]:
		var chest: Quaternion = fr["spine_03"]
		_aim(fr, "upperarm_" + s[0], "clavicle_" + s[0], chest * Vector3(s[1] * 0.75, 0.35, 0.75))
		_aim(fr, "lowerarm_" + s[0], "upperarm_" + s[0], chest * Vector3(s[1] * -0.55, 0.85, -0.45))
		fr["hand_" + s[0]] = fr["lowerarm_" + s[0]]


# ---------------------------------------------------------------- made here

## A pose: hips [pitch, yaw, roll], back [pitch, yaw, roll] spread over the spine, head likewise, and where the arms and legs point.
## (x left, y up, z ahead; degrees)
func _pose(p: Dictionary) -> Dictionary:
	var turn := func(v: Array) -> Quaternion:
		return Quaternion(Vector3.UP, deg_to_rad(v[1])) * Quaternion(Vector3.RIGHT, deg_to_rad(v[0])) * Quaternion(Vector3.BACK, deg_to_rad(v[2]))
	var third := func(v: Array, k: float) -> Array:
		return [v[0] * k, v[1] * k, v[2] * k]
	var fr := {}
	fr["pelvis"] = turn.call(p.get("hips", [0, 0, 0]))
	var back: Array = p.get("back", [0, 0, 0])
	var hd: Array = p.get("head", [0, 0, 0])
	fr["spine_01"] = fr["pelvis"] * turn.call(third.call(back, 0.33))
	fr["spine_02"] = fr["spine_01"] * turn.call(third.call(back, 0.33))
	fr["spine_03"] = fr["spine_02"] * turn.call(third.call(back, 0.34))
	fr["neck_01"] = fr["spine_03"] * turn.call(third.call(hd, 0.4))
	fr["head"] = fr["neck_01"] * turn.call(third.call(hd, 0.6))
	for s: String in ["l", "r"]:
		fr["clavicle_" + s] = fr["spine_03"]
		_aim(fr, "upperarm_" + s, "clavicle_" + s, p["arm_" + s])
		_aim(fr, "lowerarm_" + s, "upperarm_" + s, p.get("fore_" + s, p["arm_" + s]))
		fr["hand_" + s] = fr["lowerarm_" + s]
		if p.has("palm_" + s):   # turned about its own length
			fr["hand_" + s] = Quaternion((p.get("fore_" + s, p["arm_" + s]) as Vector3).normalized(), deg_to_rad(p["palm_" + s])) * fr["hand_" + s]
		_aim(fr, "thigh_" + s, "pelvis", p.get("leg_" + s, Vector3(0, -1, 0)))
		_aim(fr, "calf_" + s, "thigh_" + s, p.get("shin_" + s, p.get("leg_" + s, Vector3(0, -1, 0))))
		fr["foot_" + s] = turn.call(p.get("foot_" + s, [0, 0, 0]))
	return fr


## Poses held one after the other, with easy ways between them. The left foot stays where it is.
## (hang: in the air, the hips stay where they are instead.)
func _sequence(poses: Array, hold: float, go: float, hang := false) -> Array:
	var keys: Array = poses.map(_pose)
	var out: Array = []
	var n := keys.size()
	for i in n:
		var a: Dictionary = keys[i]
		var b: Dictionary = keys[(i + 1) % n]
		var steps := int((hold + go) * FPS)
		for f in steps:
			var u := smoothstep(0.0, 1.0, clampf((f / FPS - hold) / go, 0.0, 1.0))
			var breath := sin(TAU * f / FPS / 4.0) * 0.012
			var fr := {}
			for bone: String in a:
				fr[bone] = (a[bone] as Quaternion).slerp(b[bone], u)
			fr["spine_03"] = Quaternion(Vector3.RIGHT, breath) * fr["spine_03"]
			# where the pelvis is, with the left ankle standing still
			var hip: Vector3 = _src_rest["thigh_l"] - _src_rest["pelvis"]
			var down: Vector3 = fr["pelvis"] * hip + fr["thigh_l"] * (_src_rest["calf_l"] - _src_rest["thigh_l"]) + fr["calf_l"] * (_src_rest["foot_l"] - _src_rest["calf_l"])
			fr["at"] = _src_rest["pelvis"] if hang else _src_rest["foot_l"] - down
			out.append(fr)
	out.append(out[0].duplicate())
	return out


const UP := Vector3(0, 1, 0)
const DOWN := Vector3(0, -1, 0)

## About a minute of yoga: mountain, reach, forward fold, half lift, chair, tree on each leg, warrior on each side, triangle.
func _own_yoga() -> Array:
	var stand := {"arm_l": Vector3(0.22, -1, 0), "arm_r": Vector3(-0.22, -1, 0)}
	var pray := {"arm_l": Vector3(0.55, -0.75, 0.25), "fore_l": Vector3(-0.72, 0.42, 0.55), "arm_r": Vector3(-0.55, -0.75, 0.25), "fore_r": Vector3(0.72, 0.42, 0.55)}
	var reach := {"arm_l": Vector3(0.12, 1, 0), "arm_r": Vector3(-0.12, 1, 0), "back": [-8, 0, 0], "head": [-18, 0, 0]}
	var fold := {"hips": [72, 0, 0], "back": [62, 0, 0], "head": [20, 0, 0], "arm_l": Vector3(0.1, -1, 0.12), "arm_r": Vector3(-0.1, -1, 0.12), "leg_l": Vector3(0, -1, 0.12), "leg_r": Vector3(0, -1, 0.12), "shin_l": Vector3(0, -1, -0.02), "shin_r": Vector3(0, -1, -0.02)}
	var lift := {"hips": [62, 0, 0], "back": [18, 0, 0], "head": [-25, 0, 0], "arm_l": Vector3(0.12, -1, 0.1), "arm_r": Vector3(-0.12, -1, 0.1), "leg_l": Vector3(0, -1, 0.1), "leg_r": Vector3(0, -1, 0.1)}
	var chair := {"hips": [30, 0, 0], "back": [8, 0, 0], "arm_l": Vector3(0.18, 0.85, 0.5), "arm_r": Vector3(-0.18, 0.85, 0.5), "leg_l": Vector3(0.05, -0.68, 0.73), "leg_r": Vector3(-0.05, -0.68, 0.73), "shin_l": Vector3(0, -0.86, -0.5), "shin_r": Vector3(0, -0.86, -0.5)}
	var tree_l := {"arm_l": Vector3(0.42, 1, 0.05), "fore_l": Vector3(-0.42, 1, 0.05), "arm_r": Vector3(-0.42, 1, 0.05), "fore_r": Vector3(0.42, 1, 0.05),
		"leg_r": Vector3(-0.83, -0.5, 0.25), "shin_r": Vector3(0.86, -0.5, -0.12), "foot_r": [55, -20, 0]}
	var tree_r := {"arm_l": Vector3(0.42, 1, 0.05), "fore_l": Vector3(-0.42, 1, 0.05), "arm_r": Vector3(-0.42, 1, 0.05), "fore_r": Vector3(0.42, 1, 0.05),
		"leg_l": Vector3(0.83, -0.5, 0.25), "shin_l": Vector3(-0.86, -0.5, -0.12), "foot_l": [55, 20, 0]}
	var war_r := {"arm_l": Vector3(1, 0.03, 0), "arm_r": Vector3(-1, 0.03, 0), "head": [0, -75, 0], "leg_r": Vector3(-0.95, -0.42, 0.1), "shin_r": Vector3(-0.05, -1, 0), "foot_r": [0, -85, 0],
		"leg_l": Vector3(0.72, -0.72, 0), "shin_l": Vector3(0.72, -0.72, 0)}
	var war_l := {"arm_l": Vector3(1, 0.03, 0), "arm_r": Vector3(-1, 0.03, 0), "head": [0, 75, 0], "leg_l": Vector3(0.95, -0.42, 0.1), "shin_l": Vector3(0.05, -1, 0), "foot_l": [0, 85, 0],
		"leg_r": Vector3(-0.72, -0.72, 0), "shin_r": Vector3(-0.72, -0.72, 0)}
	var tri := {"hips": [0, 0, 32], "back": [0, 0, 38], "head": [0, 50, 0], "arm_l": Vector3(0.1, 1, 0), "arm_r": Vector3(-0.16, -1, 0.05), "leg_l": Vector3(0.5, -0.86, 0), "shin_l": Vector3(0.5, -0.86, 0),
		"leg_r": Vector3(-0.5, -0.86, 0), "shin_r": Vector3(-0.5, -0.86, 0), "foot_r": [0, -80, 0]}
	return _sequence([stand, reach, fold, lift, chair, reach, tree_l, pray, tree_r, pray, war_r, war_l, tri, pray], 2.6, 1.7)


## On the jetpack: leaning into it, eyes ahead, arms out to steer, legs trailing.
func _own_jet() -> Array:
	var a := {"hips": [46, 0, 0], "back": [-10, 0, 0], "head": [-32, 0, 0], "arm_l": Vector3(0.66, -0.6, -0.28), "fore_l": Vector3(0.4, -0.72, 0.22), "arm_r": Vector3(-0.66, -0.6, -0.28), "fore_r": Vector3(-0.4, -0.72, 0.22),
		"leg_l": Vector3(0.12, -0.78, -0.55), "shin_l": Vector3(0.08, -0.5, -0.86), "foot_l": [58, 0, 0], "leg_r": Vector3(-0.12, -0.66, -0.7), "shin_r": Vector3(-0.08, -0.6, -0.78), "foot_r": [62, 0, 0]}
	var b := a.duplicate()
	b.merge({"hips": [50, 0, 4], "arm_l": Vector3(0.74, -0.45, -0.32), "arm_r": Vector3(-0.6, -0.7, -0.24), "leg_l": Vector3(0.12, -0.68, -0.68), "leg_r": Vector3(-0.12, -0.76, -0.58), "shin_l": Vector3(0.08, -0.58, -0.8), "shin_r": Vector3(-0.08, -0.48, -0.86)}, true)
	var c := a.duplicate()
	c.merge({"hips": [44, 0, -4], "arm_l": Vector3(0.6, -0.7, -0.24), "arm_r": Vector3(-0.74, -0.45, -0.32)}, true)
	return _sequence([a, b, a, c], 0.05, 0.7, true)


## On a hoverboard: side on, left foot in front, knees bent, arms out for balance, eyes ahead.
func _own_surf() -> Array:
	var a := {"hips": [10, -78, 0], "back": [16, 8, 0], "head": [-14, 62, 0], "arm_l": Vector3(-0.3, -0.35, 0.85), "fore_l": Vector3(-0.25, 0.12, 0.95), "arm_r": Vector3(-0.2, -0.45, -0.85), "fore_r": Vector3(-0.5, 0.3, -0.75),
		"leg_l": Vector3(-0.42, -0.78, 0.46), "shin_l": Vector3(0.36, -0.9, 0.22), "foot_l": [0, -62, 0], "leg_r": Vector3(-0.42, -0.78, -0.46), "shin_r": Vector3(0.36, -0.9, -0.22), "foot_r": [0, -84, 0]}
	var b := a.duplicate()
	b.merge({"hips": [13, -76, 3], "back": [20, 4, 3], "arm_l": Vector3(-0.3, -0.2, 0.9), "fore_l": Vector3(-0.35, 0.25, 0.85), "arm_r": Vector3(-0.15, -0.3, -0.9), "fore_r": Vector3(-0.4, 0.5, -0.7),
		"leg_l": Vector3(-0.5, -0.72, 0.46), "shin_l": Vector3(0.44, -0.86, 0.22), "leg_r": Vector3(-0.5, -0.72, -0.46), "shin_r": Vector3(0.44, -0.86, -0.22)}, true)
	var c := a.duplicate()
	c.merge({"hips": [9, -80, -3], "back": [14, 10, -4], "arm_l": Vector3(-0.2, -0.45, 0.8), "arm_r": Vector3(-0.3, -0.3, -0.85)}, true)
	return _sequence([a, b, a, c], 0.15, 0.75)


## Loosening up: arms wide, over one side, over the other, arms across, hands on the hips.
func _own_stretch() -> Array:
	var stand := {"arm_l": Vector3(0.22, -1, 0), "arm_r": Vector3(-0.22, -1, 0), "leg_l": Vector3(0.12, -1, 0), "leg_r": Vector3(-0.12, -1, 0)}
	var wide := {"arm_l": Vector3(1, 0.15, -0.15), "arm_r": Vector3(-1, 0.15, -0.15), "back": [-10, 0, 0], "leg_l": Vector3(0.12, -1, 0), "leg_r": Vector3(-0.12, -1, 0)}
	var side_r := {"back": [0, 0, 34], "arm_l": Vector3(-0.35, 1, 0), "arm_r": Vector3(-0.5, -0.8, 0), "fore_r": Vector3(0.7, -0.5, 0.2), "leg_l": Vector3(0.12, -1, 0), "leg_r": Vector3(-0.12, -1, 0)}
	var side_l := {"back": [0, 0, -34], "arm_r": Vector3(0.35, 1, 0), "arm_l": Vector3(0.5, -0.8, 0), "fore_l": Vector3(-0.7, -0.5, 0.2), "leg_l": Vector3(0.12, -1, 0), "leg_r": Vector3(-0.12, -1, 0)}
	var turn_l := {"back": [0, 55, 0], "head": [0, 20, 0], "arm_l": Vector3(0.8, -0.1, -0.6), "arm_r": Vector3(0.25, 0.0, 1), "fore_r": Vector3(0.9, 0.05, 0.2), "leg_l": Vector3(0.12, -1, 0), "leg_r": Vector3(-0.12, -1, 0)}
	var turn_r := {"back": [0, -55, 0], "head": [0, -20, 0], "arm_r": Vector3(-0.8, -0.1, -0.6), "arm_l": Vector3(-0.25, 0.0, 1), "fore_l": Vector3(-0.9, 0.05, 0.2), "leg_l": Vector3(0.12, -1, 0), "leg_r": Vector3(-0.12, -1, 0)}
	return _sequence([stand, wide, side_r, stand, side_l, wide, turn_l, turn_r], 0.8, 0.9)
