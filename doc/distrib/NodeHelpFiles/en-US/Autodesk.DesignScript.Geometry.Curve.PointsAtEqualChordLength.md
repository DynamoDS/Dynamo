## In Depth
Points At Equal Chord Length will return a list of points along an input curve by dividing the curve into equal straight-line chord lengths. The number of divisions is input as an integer. The curve is divided into that many equal parts, so the node returns one fewer point than the number of divisions, all in the interior of the curve. This node will not include the end points of the curve. In the example below, we use two sets of random numbers to generate a list of points. These points are used to create a Nurbs Curve by Control Points. An integer slider is used for the divisions input in a PointsAtEqualChordLength node.
___
## Example File

![PointsAtEqualChordLength](./Autodesk.DesignScript.Geometry.Curve.PointsAtEqualChordLength_img.jpg)

