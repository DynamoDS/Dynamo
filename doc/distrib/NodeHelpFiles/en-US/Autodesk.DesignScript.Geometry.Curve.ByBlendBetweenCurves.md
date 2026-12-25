## In Depth
Curve by Blend Between Curves will create a new curve that connects two input curves. The two 'endOrStart' inputs determine whether to connect the end or start points of each curve. The created curve is tangent to the original curves at the connection points (G1 continuity). Set the isG2Continuous input to true to also match their curvature (G2 continuity). In the example below, we start with one arc and one line. We blend between the start of the arc and the end of the line to connect the two curves. Two boolean toggle nodes let us control which ends of the two curves to blend between.
___
## Example File

![ByBlendBetweenCurves](./Autodesk.DesignScript.Geometry.Curve.ByBlendBetweenCurves_img.jpg)

