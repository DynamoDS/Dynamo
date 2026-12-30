<!--- Autodesk.DesignScript.Geometry.Curve.Extrude(curve, direction, distance) --->
<!--- 5NB3FDYBJDTGURCB4X7W2I7P2TIGXAXPEUVWUMM2BTWHJ3GXRJQA --->
## In Depth
`Curve.Extrude (curve, direction, distance)` extrudes an input curve using an input vector to determine the direction of the extrusion. A separate `distance` input is used for the extrusion distance. 

In the example below, we first create a NurbsCurve using a `NurbsCurve.ByControlPoints` node, with four points defined by Number and List Create nodes as the input. A `Vector.ZAxis` node is used as the `direction` input of a `Curve.Extrude` node, and a Number node sets the `distance` input to 5.
___
## Example File

![Curve.Extrude(curve, direction, distance)](./5NB3FDYBJDTGURCB4X7W2I7P2TIGXAXPEUVWUMM2BTWHJ3GXRJQA_img.jpg)