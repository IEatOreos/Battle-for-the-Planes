"""Blender 5.2: open the built Orrery.blend in background mode and run this for a motion study."""
import bpy
from math import sin,radians,exp
from mathutils import Vector as V, Quaternion as Q
from pathlib import Path
sc=bpy.context.scene
out=Path(bpy.data.filepath).parent
objects=bpy.data.objects
C=objects['Orbit0_Pin'].location.copy()
carriers=[];axes=[]
for j in range(4):
    prefix='Orbit%d_'%j
    parts=[ob for ob in sc.objects if ob.name.startswith(prefix)]
    assert all((ob.location-C).length<.0001 for ob in parts)
    pin=objects[prefix+'Pin']
    d=sum((V(pt) for pt in pin.bound_box),V()).normalized()
    assert d.length>.99
    axes.append(d)
    for ob in parts:ob.rotation_mode='QUATERNION'
    carriers.append(parts)
co=sc.camera
co.location=C+V((1.6,-2.55,5.64))
co.rotation_euler=(C-V((0,0,.11))-co.location).to_track_quat('-Z','Y').to_euler()
co.data.lens=38
sc.render.fps=24;sc.frame_start=1;sc.frame_end=96
for frame in range(1,97):
    t=(frame-1)/24
    # Integrate the Unity click impulse, including its three-second linear decay.
    f=min(3,max(0,t-.4))
    drive=t+6*f-f*f
    angles=[drive*11,-drive*7,18*sin(drive*.31),13*sin(drive*.18)]
    turn=Q()
    for j in reversed(range(4)):
        turn=turn@Q(axes[j],radians(angles[j]))
        for ob in carriers[j]:
            ob.rotation_quaternion=turn
            ob.keyframe_insert('rotation_quaternion',frame=frame)
    objects['Pearl'].data.energy=52+42*max(0,1-f/3) if t>.4 else 52
    objects['Pearl'].data.keyframe_insert('energy',frame=frame)
sc.cycles.samples=6;sc.cycles.max_bounces=5;sc.cycles.use_denoising=True
sc.render.resolution_x=768;sc.render.resolution_y=512
sc.render.use_persistent_data=True
sc.render.image_settings.media_type='VIDEO'
sc.render.image_settings.file_format='FFMPEG'
sc.render.ffmpeg.format='MPEG4'
sc.render.ffmpeg.codec='H264'
sc.render.ffmpeg.constant_rate_factor='HIGH'
sc.render.filepath=str(out/'OrrerySpin.mp4')
bpy.ops.render.render(animation=True)

