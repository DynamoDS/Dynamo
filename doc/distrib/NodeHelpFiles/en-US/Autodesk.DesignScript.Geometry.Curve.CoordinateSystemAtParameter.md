## In Depth
Coordinate System at Parameter returns a coordinate system whose origin is the point on the input curve at the given parameter. The x-axis is aligned with the curve normal, the y-axis with the curve tangent, and the z-axis with the up-vector or binormal at that point. In the example below, we first create a Nurbs Curve using a ByControlPoints node, with a set of randomly generated points as the input. A number slider sets the parameter at which a CoordinateSystemAtParameter node creates a coordinate system on the curve.
___
## Example File

![CoordinateSystemAtParameter](./Autodesk.DesignScript.Geometry.Curve.CoordinateSystemAtParameter_img.jpg)

