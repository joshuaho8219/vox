shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

#define CUTOUT
#define WIND
#include "res://shaders/terrain_common.gdshaderinc"
