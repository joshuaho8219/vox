shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

#define CUTOUT
#include "res://shaders/terrain_common.gdshaderinc"
